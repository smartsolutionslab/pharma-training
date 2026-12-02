using System.Diagnostics;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;

/// <summary>
/// The uploads of a course version's thumbnail (#503, docs/adr/0051), checked as <see cref="ChapterUploads"/> checks a
/// chapter's file (docs/adr/0002): the module names each one <c>course-versions/{version}/thumbnails/{guid v7}.png|.jpg|.webp</c>,
/// so a name is unguessable, holds nothing a user wrote and never collides with a chapter's, and the type is read back
/// from its extension. A version takes a thumbnail only when its name was issued for the version and the blob uploaded
/// under it is a PNG, JPEG or WebP image of at most <see cref="MaxBytes"/>, its properties checked before its leading bytes.
/// </summary>
public static class ThumbnailUploads
{
    /// <summary>The largest thumbnail an editor may upload, 2 MiB.</summary>
    public const long MaxBytes = 2_097_152;

    private const string Prefix = "course-versions";

    private const string Folder = "thumbnails";

    /// <summary>The length of a Guid in its "D" format, <c>xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx</c>.</summary>
    private const int GuidLength = 36;

    /// <summary>How many leading bytes tell the three types apart: WebP names itself at bytes 8 to 11.</summary>
    private const int SignatureLength = 12;

    /// <summary>Where a WebP file names its format, after <c>RIFF</c> and the chunk's four-byte size.</summary>
    private const int WebpFormatOffset = 8;

    private static readonly ThumbnailType[] Types = [ThumbnailType.Png, ThumbnailType.Jpeg, ThumbnailType.Webp];

    /// <summary>The eight bytes every PNG file starts with.</summary>
    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>The start of every JPEG file: the start-of-image marker and the first byte of the next marker.</summary>
    private static ReadOnlySpan<byte> JpegSignature => [0xFF, 0xD8, 0xFF];

    private static ReadOnlySpan<byte> Riff => "RIFF"u8;

    private static ReadOnlySpan<byte> Webp => "WEBP"u8;

    /// <summary>A new name for one upload of a thumbnail of the type for the version.</summary>
    public static BlobName NameFor(
        CourseVersionId version,
        ThumbnailType type)
    {
        Ensure.That(version).IsNotNull();
        return BlobName.From($"{PrefixOf(version)}{Guid.CreateVersion7():D}{ExtensionOf(Defined(type))}");
    }

    /// <summary>The type of the thumbnail, when the file is a name <see cref="NameFor"/> issues for the version, exactly; none otherwise.</summary>
    public static Option<ThumbnailType> IsIssuedFor(
        BlobReference file,
        CourseVersionId version)
    {
        Ensure.That(file).IsNotNull();
        Ensure.That(version).IsNotNull();

        var prefix = PrefixOf(version);
        var name = file.Value;
        foreach (var type in Types)
        {
            var extension = ExtensionOf(type);
            if (name.Length == prefix.Length + GuidLength + extension.Length
                && name.StartsWith(prefix, StringComparison.Ordinal)
                && name.EndsWith(extension, StringComparison.Ordinal)
                && IsIssuedGuid(name.Substring(prefix.Length, GuidLength)))
            {
                return Option<ThumbnailType>.Some(type);
            }
        }

        return Option<ThumbnailType>.None;
    }

    /// <summary>
    /// The type of a thumbnail a version holds, read from its extension. A version's thumbnail is a name the module issued,
    /// possibly for the version it was drafted from, so only the extension is read, not the version in the name. None for a
    /// name with no thumbnail's extension, which only a row changed past the module's rules holds.
    /// </summary>
    public static Option<ThumbnailType> TypeOf(BlobReference thumbnail)
    {
        Ensure.That(thumbnail).IsNotNull();

        foreach (var type in Types)
        {
            if (thumbnail.Value.EndsWith(ExtensionOf(type), StringComparison.Ordinal))
            {
                return Option<ThumbnailType>.Some(type);
            }
        }

        return Option<ThumbnailType>.None;
    }

    /// <summary>The content type the browser uploads a thumbnail of the type with.</summary>
    public static string ContentTypeOf(ThumbnailType type) => Defined(type) switch
    {
        ThumbnailType.Png => "image/png",
        ThumbnailType.Jpeg => "image/jpeg",
        ThumbnailType.Webp => "image/webp",
        _ => throw new UnreachableException($"{type} is no thumbnail type."),
    };

    /// <summary>
    /// The headers a read URL on a thumbnail is signed with: the type's content type, as an attachment. Inline stays for
    /// PDF and MP4 alone (docs/adr/0002); a browser ignores the disposition of an <c>img</c>, so the image still shows on
    /// a card, and a direct visit downloads it rather than rendering it on the storage origin.
    /// </summary>
    public static BlobReadHeaders ReadHeadersFor(ThumbnailType type) => BlobReadHeaders.Attachment(ContentTypeOf(type));

    /// <summary>
    /// Whether the file may become the version's thumbnail: a name issued for the version's thumbnails, under which a
    /// block blob of the type's content type (in any case, with any parameters), 1 byte to <see cref="MaxBytes"/>, was put
    /// directly, not created by a server-side copy, with no content disposition or encoding of the uploader's, and whose
    /// own first 12 bytes are the type's. Answers the thumbnail's type.
    /// </summary>
    public static async Task<Result<ThumbnailType, ApiError>> AcceptAsync(
        IStoredBlobs blobs,
        BlobReference file,
        CourseVersionId version,
        CancellationToken cancellationToken)
    {
        Ensure.That(blobs).IsNotNull();

        var issued = IsIssuedFor(file, version);
        if (!issued.HasValue) return Failure(CourseVersionFailures.InvalidThumbnailFile());

        var type = issued.Value;
        // An issued name is a blob name: the module wrote it.
        var stored = await blobs.FindAsync(BlobName.From(file.Value), cancellationToken);
        if (!stored.HasValue) return Failure(CourseVersionFailures.UploadNotFound());

        if (!IsWhatTheTypeTakes(stored.Value, type)) return Failure(CourseVersionFailures.ThumbnailNotAccepted());

        // The read carries the found blob's ETag: a blob replaced since its lookup answers no bytes and is refused.
        var start = await blobs.ReadStartAsync(stored.Value, SignatureLength, cancellationToken);
        if (!StartsAsTheTypeDoes(start.Span, type)) return Failure(CourseVersionFailures.ThumbnailNotAccepted());

        return Success(type);
    }

    private static bool IsWhatTheTypeTakes(
        StoredBlob blob,
        ThumbnailType type)
    {
        var mediaType = blob.ContentType.Split(';', 2)[0].Trim();
        return blob.IsBlockBlob
            && !blob.IsCopy
            && blob.ContentDisposition is null
            && blob.ContentEncoding is null
            && blob.Length > 0
            && blob.Length <= MaxBytes
            && string.Equals(mediaType, ContentTypeOf(type), StringComparison.OrdinalIgnoreCase);
    }

    private static bool StartsAsTheTypeDoes(
        ReadOnlySpan<byte> start,
        ThumbnailType type) => type switch
        {
            ThumbnailType.Png => start.StartsWith(PngSignature),
            ThumbnailType.Jpeg => start.StartsWith(JpegSignature),
            ThumbnailType.Webp => start.Length >= SignatureLength
                && start.StartsWith(Riff)
                && start.Slice(WebpFormatOffset, Webp.Length).SequenceEqual(Webp),
            _ => throw new UnreachableException($"{type} is no thumbnail type."),
        };

    /// <summary>The type, when it is one of the three; any other value is a bug of the caller, which checked it first.</summary>
    private static ThumbnailType Defined(ThumbnailType type)
    {
        Ensure.That((int)type, nameof(type)).Satisfies(
            _ => Enum.IsDefined(type),
            "A thumbnail is a PNG, JPEG or WebP image.");
        return type;
    }

    /// <summary>A Guid as <see cref="NameFor"/> writes it, in lower case: "D" parsing alone would take upper case too.</summary>
    private static bool IsIssuedGuid(string segment) =>
        Guid.TryParseExact(segment, "D", out var parsed) && string.Equals(
            segment,
            parsed.ToString("D"),
            StringComparison.Ordinal);

    private static string PrefixOf(CourseVersionId version) => $"{Prefix}/{version.Value:D}/{Folder}/";

    private static string ExtensionOf(ThumbnailType type) => type switch
    {
        ThumbnailType.Png => ".png",
        ThumbnailType.Jpeg => ".jpg",
        ThumbnailType.Webp => ".webp",
        _ => throw new UnreachableException($"{type} is no thumbnail type."),
    };
}

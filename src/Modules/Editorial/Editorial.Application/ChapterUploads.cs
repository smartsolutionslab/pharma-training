using System.Diagnostics;
using System.Text;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;

/// <summary>
/// The uploads of chapters' PDFs and videos (docs/adr/0002): the module names each one
/// <c>course-versions/{version}/{guid v7}.pdf|.mp4</c>, so a name is unguessable and holds nothing a user wrote, and a
/// chapter takes a file only when its name was issued for the chapter's version and kind and the blob uploaded under it
/// is what the kind asks for, since a signed upload URL limits neither size nor content type.
/// </summary>
public static class ChapterUploads
{
    /// <summary>The largest PDF an editor may upload, 50 MiB.</summary>
    public const long MaxPdfBytes = 52_428_800;

    /// <summary>The largest video an editor may upload, 2 GiB: one browser upload within the URL's fifteen minutes.</summary>
    public const long MaxVideoBytes = 2_147_483_648;

    private const string Prefix = "course-versions";

    private const string PdfContentType = "application/pdf";

    private const string VideoContentType = "video/mp4";

    /// <summary>Where an MP4's first box names its type, <c>ftyp</c>: after the box's four-byte size.</summary>
    private const int BoxTypeOffset = 4;

    /// <summary>Where an MP4's ftyp box names its major brand: after the box's size and type.</summary>
    private const int MajorBrandOffset = 8;

    /// <summary>The length of a brand, four ASCII characters.</summary>
    private const int BrandLength = 4;

    /// <summary>
    /// The major brands of an MP4 file, matched exactly (ordinal, the trailing space included): the ISO base media brands
    /// an MP4 writer names (ISO/IEC 14496-12, <c>isom</c> and <c>iso2</c> to <c>iso9</c>), MP4 itself (ISO/IEC 14496-14,
    /// <c>mp41</c>, <c>mp42</c>), AVC in MP4 (<c>avc1</c>), DASH segments (<c>dash</c>), CMAF (<c>cmfc</c>, <c>cmf2</c>),
    /// Apple's MP4 video (<c>M4V </c>), Sony's XAVC and MP4 video (<c>XAVC</c>, <c>MSNV</c>) and the mobile MP4 brand
    /// <c>mmp4</c>. A QuickTime movie, a HEIF or AVIF image, a 3GP file or a Flash video (<c>f4v </c>) also starts with an
    /// ftyp box, but names a brand of its own and is refused.
    /// </summary>
    private static readonly string[] Mp4MajorBrands =
    [
        "isom", "iso2", "iso3", "iso4", "iso5", "iso6", "iso7", "iso8", "iso9", "mp41", "mp42", "avc1", "dash", "cmfc", "cmf2", "M4V ", "XAVC", "MSNV", "mmp4",
    ];

    /// <summary>The header every PDF file starts with.</summary>
    private static ReadOnlySpan<byte> PdfHeader => "%PDF-"u8;

    /// <summary>The type of the box an MP4 file starts with, at bytes 4 to 7.</summary>
    private static ReadOnlySpan<byte> FileTypeBox => "ftyp"u8;

    /// <summary>How many leading bytes tell a PDF or an MP4: the longer of the two signatures, read from the start.</summary>
    private static int SignatureLength => Math.Max(PdfHeader.Length, MajorBrandOffset + BrandLength);

    /// <summary>A new name for one upload of a PDF or video for the version.</summary>
    public static BlobName NameFor(
        CourseVersionIdentifier version,
        ChapterKind kind)
    {
        Ensure.That(version).IsNotNull();
        return IssuedUploads.NameFor(PrefixOf(version), ExtensionOf(TakingAFile(kind)));
    }

    /// <summary>Whether the file is a name <see cref="NameFor"/> issues for the version and kind, exactly.</summary>
    public static bool IsIssuedFor(
        BlobReference file,
        CourseVersionIdentifier version,
        ChapterKind kind)
    {
        Ensure.That(file).IsNotNull();
        Ensure.That(version).IsNotNull();

        if (kind is not (ChapterKind.Pdf or ChapterKind.Video)) return false;

        return IssuedUploads.IsIssued(file, PrefixOf(version), ExtensionOf(kind));
    }

    /// <summary>The content type the browser uploads a file of the kind with.</summary>
    public static UploadContentType ContentTypeOf(ChapterKind kind) => TakingAFile(kind) switch
    {
        ChapterKind.Pdf => UploadContentType.From(PdfContentType),
        ChapterKind.Video => UploadContentType.From(VideoContentType),
        _ => throw new UnreachableException($"A {kind} chapter has no file."),
    };

    /// <summary>
    /// The headers a read URL on a file of the kind is signed with: the kind's content type, shown inline (#41). The
    /// type comes from the kind, never from the stored blob, as an upload is accepted only with the kind's type.
    /// </summary>
    public static BlobReadHeaders ReadHeadersFor(ChapterKind kind) => BlobReadHeaders.Inline(ContentTypeOf(kind).Value);

    /// <summary>The most bytes a file of the kind may have.</summary>
    public static UploadSize MaxBytesOf(ChapterKind kind) => TakingAFile(kind) switch
    {
        ChapterKind.Pdf => UploadSize.From(MaxPdfBytes),
        ChapterKind.Video => UploadSize.From(MaxVideoBytes),
        _ => throw new UnreachableException($"A {kind} chapter has no file."),
    };

    /// <summary>
    /// Whether the file may become the content of a chapter of the version and kind: a name issued for them, under which
    /// a block blob of the kind's content type (in any case, with any parameters), not empty and at most the kind's size,
    /// was put directly, not created by a server-side copy, which an upload URL also allows, with no content disposition
    /// or encoding of the uploader's, and whose own leading bytes
    /// are the kind's: a PDF starts with <c>%PDF-</c>, an MP4 has <c>ftyp</c> at bytes 4 to 7 and an MP4 major brand at
    /// bytes 8 to 11. The declared content type is the uploader's word; the bytes are the file's. Answers the blob the
    /// lookup found, whose ETag a later read of the whole file carries.
    /// </summary>
    public static async Task<Result<StoredBlob>> AcceptAsync(
        IStoredBlobs blobs,
        BlobReference file,
        CourseVersionIdentifier version,
        ChapterKind kind,
        CancellationToken cancellationToken)
    {
        Ensure.That(blobs).IsNotNull();

        if (!IsIssuedFor(file, version, kind)) return CourseVersionFailures.InvalidChapterFile();

        var signature = new UploadSignature(
            UploadSignatureLength.From(SignatureLength),
            start => StartsAsTheKindDoes(start.Span, kind));
        var expected = new ExpectedUpload(ContentTypeOf(kind), MaxBytesOf(kind), signature);
        return await IssuedUploads.AcceptAsync(
            blobs,
            file,
            expected,
            CourseVersionFailures.UploadNotAccepted(),
            cancellationToken);
    }

    private static bool StartsAsTheKindDoes(
        ReadOnlySpan<byte> start,
        ChapterKind kind) => kind switch
        {
            ChapterKind.Pdf => start.StartsWith(PdfHeader),
            ChapterKind.Video => start.Length >= MajorBrandOffset + BrandLength
                && start.Slice(BoxTypeOffset, FileTypeBox.Length).SequenceEqual(FileTypeBox)
                && IsMp4MajorBrand(start.Slice(MajorBrandOffset, BrandLength)),
            _ => throw new UnreachableException($"A {kind} chapter has no file."),
        };

    private static bool IsMp4MajorBrand(ReadOnlySpan<byte> brand) => Mp4MajorBrands.Contains(
        Encoding.ASCII.GetString(brand),
        StringComparer.Ordinal);

    /// <summary>The kind, when it takes a file; a text chapter's has none, and asking for it is a bug.</summary>
    private static ChapterKind TakingAFile(ChapterKind kind)
    {
        Ensure.That((int)kind, nameof(kind)).Satisfies(
            _ => kind is ChapterKind.Pdf or ChapterKind.Video,
            "Only a PDF or video chapter has a file.");
        return kind;
    }

    private static string PrefixOf(CourseVersionIdentifier version) => $"{Prefix}/{version.Value:D}/";

    private static string ExtensionOf(ChapterKind kind) => kind switch
    {
        ChapterKind.Pdf => ".pdf",
        ChapterKind.Video => ".mp4",
        _ => throw new UnreachableException($"A {kind} chapter has no file."),
    };
}

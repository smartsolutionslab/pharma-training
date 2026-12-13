using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;

/// <summary>
/// The rule every upload of the module follows (docs/adr/0002), whatever it uploads: a chapter's file
/// (<see cref="ChapterUploads"/>) or a thumbnail (<see cref="ThumbnailUploads"/>). The module issues the name,
/// <c>{prefix}{guid v7}{extension}</c>, so it is unguessable and holds nothing a user wrote, signs an upload URL on it for
/// a draft only, and accepts the blob uploaded under it only when the blob is what the upload expects, since a signed
/// upload URL limits neither size nor content type.
/// </summary>
public static class IssuedUploads
{
    /// <summary>The length of a Guid in its "D" format, <c>xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx</c>.</summary>
    private const int GuidLength = 36;

    /// <summary>A new name under the prefix with the extension: a Guid v7 in lower case between them.</summary>
    public static BlobName NameFor(
        string prefix,
        string extension) => BlobName.From($"{prefix}{Guid.CreateVersion7():D}{extension}");

    /// <summary>Whether the file is a name <see cref="NameFor"/> issues with the prefix and extension, exactly.</summary>
    public static bool IsIssued(
        BlobReference file,
        string prefix,
        string extension)
    {
        Ensure.That(file).IsNotNull();
        Ensure.That(prefix).IsNotNull();
        Ensure.That(extension).IsNotNull();

        var name = file.Value;
        return name.Length == prefix.Length + GuidLength + extension.Length
            && name.StartsWith(prefix, StringComparison.Ordinal)
            && name.EndsWith(extension, StringComparison.Ordinal)
            && IsIssuedGuid(name.Substring(prefix.Length, GuidLength));
    }

    /// <summary>
    /// Whether the blob uploaded under an issued name is what the upload expects: a block blob of the expected content
    /// type (in any case, with any parameters), not empty and at most the expected size, put directly, not created by a
    /// server-side copy, which an upload URL also allows, with no content disposition or encoding of the uploader's, and
    /// whose own leading bytes are the expected ones. The declared content type is the uploader's word; the bytes are the
    /// file's. A name nothing was uploaded under is not found; any other blob is refused with
    /// <paramref name="notAccepted"/>. Answers the blob the lookup found, whose ETag a later read carries. The caller
    /// checks first that the name was issued.
    /// </summary>
    public static async Task<Result<StoredBlob, ApiError>> AcceptAsync(
        IStoredBlobs blobs,
        BlobReference file,
        ExpectedUpload expected,
        ApiError notAccepted,
        CancellationToken cancellationToken)
    {
        Ensure.That(blobs).IsNotNull();
        Ensure.That(file).IsNotNull();
        Ensure.That(expected).IsNotNull();
        Ensure.That(notAccepted).IsNotNull();

        // An issued name is a blob name: the module wrote it.
        var stored = await blobs.FindAsync(BlobName.From(file.Value), cancellationToken);
        if (!stored.HasValue) return Failure(CourseVersionFailures.UploadNotFound());

        if (!IsWhatIsExpected(stored.Value, expected)) return Failure(notAccepted);

        // The read carries the found blob's ETag: a blob replaced since its lookup answers no bytes and is refused.
        var start = await blobs.ReadStartAsync(stored.Value, expected.SignatureLength, cancellationToken);
        if (!expected.StartsAsExpected(start)) return Failure(notAccepted);

        return Success(stored.Value);
    }

    /// <summary>
    /// A new name from <paramref name="nameFor"/> and an upload URL on it, for fifteen minutes, when the version exists
    /// and takes uploads: the empty Guid and a version the store does not find are not found, and a version that takes
    /// no upload is refused with its own rule. Nothing is stored.
    /// </summary>
    public static async Task<Result<SignedUpload, ApiError>> SignForDraftAsync(
        ICourseVersionStore versions,
        IBlobUrls urls,
        Guid version,
        Func<CourseVersionId, BlobName> nameFor,
        CancellationToken cancellationToken)
    {
        Ensure.That(versions).IsNotNull();
        Ensure.That(urls).IsNotNull();
        Ensure.That(nameFor).IsNotNull();

        if (version == Guid.Empty) return Failure(CourseVersionFailures.NotFound(version));

        var id = CourseVersionId.From(version);
        var found = await versions.FindAsync(id, cancellationToken);
        if (!found.HasValue) return Failure(CourseVersionFailures.NotFound(version));

        var accepts = found.Value.AcceptsUploads();
        if (accepts.IsFailure) return Failure(CourseVersionFailures.From(accepts.Error));

        var name = nameFor(id);
        var url = await urls.CreateUploadUrlAsync(
            name,
            BlobUrlLifetime.From(BlobUrlLifetime.Maximum),
            cancellationToken);
        return Success(new SignedUpload(name, url));
    }

    private static bool IsWhatIsExpected(
        StoredBlob blob,
        ExpectedUpload expected)
    {
        var mediaType = blob.ContentType.Split(';', 2)[0].Trim();
        // A read URL serves the blob with the disposition and encoding its uploader set: the module sets those, not the uploader.
        return blob.IsBlockBlob
            && !blob.IsCopy
            && blob.ContentDisposition is null
            && blob.ContentEncoding is null
            && blob.Length > 0
            && blob.Length <= expected.MaxBytes
            && string.Equals(mediaType, expected.ContentType, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>A Guid as <see cref="NameFor"/> writes it, in lower case: "D" parsing alone would take upper case too.</summary>
    private static bool IsIssuedGuid(string segment) =>
        Guid.TryParseExact(segment, "D", out var parsed) && string.Equals(
            segment,
            parsed.ToString("D"),
            StringComparison.Ordinal);
}

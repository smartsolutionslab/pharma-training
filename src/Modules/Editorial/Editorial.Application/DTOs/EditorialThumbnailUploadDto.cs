namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;

/// <summary>
/// Where the browser uploads a course version's thumbnail (#503): a PUT to <c>UploadUrl</c> with
/// <c>x-ms-blob-type: BlockBlob</c> and <c>Content-Type: ContentType</c>, of at most <c>MaxBytes</c>, before
/// <c>ExpiresAt</c>; the thumbnail then names <c>BlobName</c> as its file.
/// </summary>
public sealed record EditorialThumbnailUploadDto(
    string BlobName,
    Uri UploadUrl,
    DateTimeOffset ExpiresAt,
    string ContentType,
    long MaxBytes);

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;

/// <summary>An issued thumbnail upload as the module's endpoint answers it.</summary>
public static class ThumbnailUploadMappings
{
    public static EditorialThumbnailUploadDto ToDto(this ThumbnailUpload upload)
    {
        Ensure.That(upload).IsNotNull();
        return new EditorialThumbnailUploadDto(upload.Name.Value, upload.Url.Url, upload.Url.ExpiresAt, upload.ContentType, upload.MaxBytes);
    }
}

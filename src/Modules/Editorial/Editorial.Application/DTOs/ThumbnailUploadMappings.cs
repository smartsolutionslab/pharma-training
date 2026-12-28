namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;

/// <summary>An issued thumbnail upload as the module's endpoint answers it.</summary>
public static class ThumbnailUploadMappings
{
    extension(ThumbnailUpload upload)
    {
        public EditorialThumbnailUploadDto ToDto()
        {
            Ensure.That(upload).IsNotNull();
            return new EditorialThumbnailUploadDto(
                upload.Name.Value,
                upload.Url.Url,
                upload.Url.ExpiresAt,
                upload.ContentType.Value,
                upload.MaxBytes.Value);
        }
    }
}

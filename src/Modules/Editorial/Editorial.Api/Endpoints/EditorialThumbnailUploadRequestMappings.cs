using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Queries.RequestThumbnailUpload;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Api.Endpoints;

/// <summary>The thumbnail upload request as the query that signs it; an undefined type is refused before it is mapped.</summary>
internal static class EditorialThumbnailUploadRequestMappings
{
    extension(EditorialThumbnailUploadRequest request)
    {
        public RequestThumbnailUpload ToRequestThumbnailUpload(CourseVersionIdentifier version) =>
            new(version, request.Type.ToThumbnailType());
    }
}

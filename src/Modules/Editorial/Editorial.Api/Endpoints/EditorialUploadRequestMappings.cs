using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Queries.RequestChapterUpload;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Api.Endpoints;

/// <summary>The upload request as the query that signs it; an undefined kind is refused before it is mapped.</summary>
internal static class EditorialUploadRequestMappings
{
    extension(EditorialUploadRequest request)
    {
        public RequestChapterUpload ToRequestChapterUpload(CourseVersionIdentifier version) =>
            new(version, request.Kind.ToEditorialChapterKind());
    }
}

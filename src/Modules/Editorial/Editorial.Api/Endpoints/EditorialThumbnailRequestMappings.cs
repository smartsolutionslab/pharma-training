using System.Diagnostics.CodeAnalysis;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Api.Endpoints;

/// <summary>The values the body names, made by their factories; what a refused one answers is the endpoint's to say.</summary>
internal static class EditorialThumbnailRequestMappings
{
    extension(EditorialThumbnailRequest? request)
    {
        public bool TryToBlobReference([NotNullWhen(true)] out BlobReference? blobReference) =>
            BlobReference.TryFrom(request?.File, out blobReference);
    }
}

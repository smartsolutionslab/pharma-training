using System.Diagnostics.CodeAnalysis;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Api.Endpoints;

/// <summary>The values the body names, made by their factories; what a refused one answers is the endpoint's to say.</summary>
internal static class ReturnEditorialCourseVersionRequestMappings
{
    extension(ReturnEditorialCourseVersionRequest? request)
    {
        public bool TryToReturnReason([NotNullWhen(true)] out ReturnReason? returnReason) =>
            ReturnReason.TryFrom(request?.Reason, out returnReason);
    }
}

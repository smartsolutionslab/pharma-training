using System.Diagnostics.CodeAnalysis;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Api.Endpoints;

/// <summary>The values the body names, made by their factories; what a refused one answers is the endpoint's to say.</summary>
internal static class CreateEditorialCourseRequestMappings
{
    extension(CreateEditorialCourseRequest request)
    {
        public bool TryToCourseTitle([NotNullWhen(true)] out CourseTitle? courseTitle) =>
            CourseTitle.TryFrom(request.Title, out courseTitle);
    }
}

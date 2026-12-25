using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Application.Consumers;

/// <summary>What Catalog reads from <see cref="CourseThumbnailReleasedV1"/>, as its own values; one a value refuses is thrown by its factory.</summary>
internal static class CourseThumbnailReleasedV1Mappings
{
    extension(CourseThumbnailReleasedV1 message)
    {
        public CourseVersionIdentifier ToCourseVersionIdentifier() => CourseVersionIdentifier.From(message.CourseVersionId);
    }
}

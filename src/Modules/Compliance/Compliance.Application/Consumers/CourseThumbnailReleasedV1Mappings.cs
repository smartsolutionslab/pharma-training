using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Courses;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Consumers;

/// <summary>What Compliance reads from <see cref="CourseThumbnailReleasedV1"/>, as its own values; one a value refuses is thrown by its factory.</summary>
internal static class CourseThumbnailReleasedV1Mappings
{
    extension(CourseThumbnailReleasedV1 message)
    {
        public CourseVersionIdentifier ToCourseVersionIdentifier() => CourseVersionIdentifier.From(message.CourseVersionId);
    }
}

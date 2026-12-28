using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Courses;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Consumers;

/// <summary>What Compliance reads from <see cref="CourseVersionRetiredV1"/>, as its own values; one a value refuses is thrown by its factory.</summary>
internal static class CourseVersionRetiredV1Mappings
{
    extension(CourseVersionRetiredV1 message)
    {
        public CourseVersionIdentifier ToCourseVersionIdentifier() => CourseVersionIdentifier.From(message.CourseVersionId);

        public CourseIdentifier ToCourseIdentifier() => CourseIdentifier.From(message.CourseId);
    }
}

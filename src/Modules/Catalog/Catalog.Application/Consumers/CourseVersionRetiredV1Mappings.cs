using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Application.Consumers;

/// <summary>What Catalog reads from <see cref="CourseVersionRetiredV1"/>, as its own values; one a value refuses is thrown by its factory.</summary>
internal static class CourseVersionRetiredV1Mappings
{
    extension(CourseVersionRetiredV1 message)
    {
        public CourseVersionIdentifier ToCourseVersionIdentifier() => CourseVersionIdentifier.From(message.CourseVersionId);

        public CourseIdentifier ToCourseIdentifier() => CourseIdentifier.From(message.CourseId);
    }
}

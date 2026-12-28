using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Consumers;

/// <summary>What Editorial reads from <see cref="CourseContentIndexRequestedV1"/>, as its own values; one a value refuses is thrown by its factory.</summary>
internal static class CourseContentIndexRequestedV1Mappings
{
    extension(CourseContentIndexRequestedV1 message)
    {
        public CourseIdentifier ToCourseIdentifier() => CourseIdentifier.From(message.CourseId);
    }
}

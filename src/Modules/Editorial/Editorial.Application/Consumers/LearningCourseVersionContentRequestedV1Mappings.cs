using SmartSolutionsLab.PharmaTraining.Contracts.Learning;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Consumers;

/// <summary>What Editorial reads from <see cref="LearningCourseVersionContentRequestedV1"/>, as its own values; one a value refuses is thrown by its factory.</summary>
internal static class LearningCourseVersionContentRequestedV1Mappings
{
    extension(LearningCourseVersionContentRequestedV1 message)
    {
        public CourseVersionIdentifier ToCourseVersionIdentifier() => CourseVersionIdentifier.From(message.CourseVersionId);
    }
}

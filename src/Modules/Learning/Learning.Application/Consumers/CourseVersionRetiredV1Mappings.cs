using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.ReadModels;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.Consumers;

/// <summary>What Learning reads from <see cref="CourseVersionRetiredV1"/>, as its own values; one a value refuses is thrown by its factory.</summary>
internal static class CourseVersionRetiredV1Mappings
{
    extension(CourseVersionRetiredV1 message)
    {
        public CourseVersionIdentifier ToCourseVersionIdentifier() => CourseVersionIdentifier.From(message.CourseVersionId);

        public CourseVersionRetirement ToCourseVersionRetirement() =>
            new()
            {
                CourseVersionId = CourseVersionIdentifier.From(message.CourseVersionId),
                CourseId = CourseIdentifier.From(message.CourseId),
            };
    }
}

using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.Consumers;

/// <summary>What Assessment reads from <see cref="TestDefinitionPublishedV2"/>, as its own values; one a value refuses is thrown by its factory.</summary>
internal static class TestDefinitionPublishedV2Mappings
{
    extension(TestDefinitionPublishedV2 message)
    {
        public CourseVersionIdentifier ToCourseVersionIdentifier() => CourseVersionIdentifier.From(message.CourseVersionId);
    }
}

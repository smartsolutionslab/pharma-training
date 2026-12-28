using SmartSolutionsLab.PharmaTraining.Contracts.Assessment;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Consumers;

/// <summary>What Editorial reads from <see cref="AssessmentTestDefinitionRequestedV1"/>, as its own values; one a value refuses is thrown by its factory.</summary>
internal static class AssessmentTestDefinitionRequestedV1Mappings
{
    extension(AssessmentTestDefinitionRequestedV1 message)
    {
        public CourseVersionIdentifier ToCourseVersionIdentifier() => CourseVersionIdentifier.From(message.CourseVersionId);
    }
}

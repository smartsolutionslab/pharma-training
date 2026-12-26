using SmartSolutionsLab.PharmaTraining.Contracts.Learning;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Courses;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Members;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Progress;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Consumers;

/// <summary>What Compliance reads from <see cref="LearningSessionStartedV1"/>, as its own values; one a value refuses is thrown by its factory.</summary>
internal static class LearningSessionStartedV1Mappings
{
    extension(LearningSessionStartedV1 message)
    {
        public LearningSessionId ToLearningSessionId() => LearningSessionId.From(message.SessionId);

        public PersonId ToPersonId() => PersonId.From(message.PersonId);

        public CourseId ToCourseId() => CourseId.From(message.CourseId);

        public CourseVersionId ToCourseVersionId() => CourseVersionId.From(message.CourseVersionId);
    }
}

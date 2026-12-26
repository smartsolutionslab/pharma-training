using SmartSolutionsLab.PharmaTraining.Contracts.Learning;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.Consumers;

/// <summary>What Assessment reads from <see cref="ContentCompletedV1"/>, as its own values; one a value refuses is thrown by its factory.</summary>
internal static class ContentCompletedV1Mappings
{
    extension(ContentCompletedV1 message)
    {
        public LearningSessionId ToLearningSessionId() => LearningSessionId.From(message.SessionId);

        public PersonId ToPersonId() => PersonId.From(message.PersonId);

        public CourseId ToCourseId() => CourseId.From(message.CourseId);

        public CourseVersionId ToCourseVersionId() => CourseVersionId.From(message.CourseVersionId);

        /// <summary>When the event was published.</summary>
        public Timestamp ToTimestamp() => Timestamp.From(message.Metadata.OccurredAt);
    }
}

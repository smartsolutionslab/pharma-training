using SmartSolutionsLab.PharmaTraining.Contracts.Learning;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.ReadModels;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.Consumers;

/// <summary>What Assessment reads from <see cref="ContentCompletedV1"/>, as its own values; one a value refuses is thrown by its factory.</summary>
internal static class ContentCompletedV1Mappings
{
    extension(ContentCompletedV1 message)
    {
        public LearningSessionIdentifier ToLearningSessionIdentifier() => LearningSessionIdentifier.From(message.SessionId);

        public PersonIdentifier ToPersonIdentifier() => PersonIdentifier.From(message.PersonId);

        public CourseIdentifier ToCourseIdentifier() => CourseIdentifier.From(message.CourseId);

        public CourseVersionIdentifier ToCourseVersionIdentifier() => CourseVersionIdentifier.From(message.CourseVersionId);

        /// <summary>When the event was published.</summary>
        public Timestamp ToTimestamp() => Timestamp.From(message.Metadata.OccurredAt);

        /// <summary>The event's identifier, the same on every delivery.</summary>
        public IntegrationEventIdentifier ToIntegrationEventIdentifier() =>
            IntegrationEventIdentifier.From(message.Metadata.EventIdentifier);

        /// <summary>The record that the event was handled, at <paramref name="handledAt"/>.</summary>
        public HandledContentCompletion ToHandledContentCompletion(Timestamp handledAt) =>
            new()
            {
                EventIdentifier = message.ToIntegrationEventIdentifier(),
                SessionId = message.ToLearningSessionIdentifier(),
                HandledAt = handledAt,
            };
    }
}

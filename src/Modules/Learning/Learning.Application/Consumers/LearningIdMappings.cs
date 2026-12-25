using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.Consumers;

/// <summary>The ids an event names, as Learning's own.</summary>
internal static class LearningIdMappings
{
    extension(Guid id)
    {
        public ChapterId ToChapterId() => ChapterId.From(id);

        public LearningSessionId ToLearningSessionId() => LearningSessionId.From(id);
    }
}

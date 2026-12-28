using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.Consumers;

/// <summary>The ids an event names, as Learning's own.</summary>
internal static class LearningIdentifierMappings
{
    extension(Guid id)
    {
        public ChapterIdentifier ToChapterIdentifier() => ChapterIdentifier.From(id);

        public LearningSessionIdentifier ToLearningSessionIdentifier() => LearningSessionIdentifier.From(id);
    }
}

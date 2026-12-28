using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.ReadModels;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Infrastructure.EventStore;

/// <summary>
/// A stored view as Learning's own values. A blank view, which never saw its session start, holds no learner, course or
/// version, only empty Guids, and maps to none: no learner ever had such a session shown or resumed.
/// </summary>
public static class LearningSessionViewMappings
{
    extension(LearningSessionView view)
    {
        public ViewedSession? ToViewedSession()
        {
            Ensure.That(view).IsNotNull();

            if (view.LearnerId == Guid.Empty) return null;

            return new ViewedSession(
                LearningSessionIdentifier.From(view.Id),
                PersonIdentifier.From(view.LearnerId),
                CourseIdentifier.From(view.CourseId),
                CourseVersionIdentifier.From(view.CourseVersionId),
                view.Status,
                Timestamp.From(view.StartedAt),
                [.. view.Chapters.Select(ToViewedChapter)]);
        }
    }

    private static ViewedChapter ToViewedChapter(LearningSessionChapterView chapter) =>
        new(
            ChapterIdentifier.From(chapter.ChapterId),
            chapter.Kind,
            ProgressPercent.From(chapter.ProgressPercent),
            chapter.Completed ? ChapterCompletion.Completed : ChapterCompletion.Open);
}

using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.ReadModels;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.DTOs;

public static class LearningSessionMappings
{
    extension(ViewedSession session)
    {
        /// <summary>The session's view, its chapters in the reading order of its version's copy.</summary>
        public LearningSessionDto ToDto(CourseVersionCopy version)
        {
            Ensure.That(session).IsNotNull();
            Ensure.That(version).IsNotNull();

            var chapters = session.Chapters.ToDictionary(chapter => chapter.Id);
            return new LearningSessionDto(
                session.Id.Value,
                session.Course.Value,
                session.CourseVersion.Value,
                ToStatus(session.Status),
                [.. version.Chapters
                    .Where(chapter => chapters.ContainsKey(chapter.ChapterId))
                    .OrderBy(chapter => chapter.Position.Value)
                    .Select(chapter => ToChapterDto(chapters[chapter.ChapterId], chapter.Position))]);
        }
    }

    private static LearningSessionChapterDto ToChapterDto(
        ViewedChapter chapter,
        ChapterPosition position) =>
        new(
            chapter.Id.Value,
            position.Value,
            ToKind(chapter.Kind),
            chapter.Progress.Value,
            chapter.Completion == ChapterCompletion.Completed);

    private static LearningSessionStatus ToStatus(SessionStatus status) => status switch
    {
        SessionStatus.InProgress => LearningSessionStatus.InProgress,
        SessionStatus.ContentCompleted => LearningSessionStatus.ContentCompleted,
        SessionStatus.Finished => LearningSessionStatus.Finished,
        _ => throw new InvalidOperationException($"Session status {status} has no counterpart on the wire."),
    };

    private static LearningChapterKind ToKind(ChapterKind kind) => kind switch
    {
        ChapterKind.Text => LearningChapterKind.Text,
        ChapterKind.Pdf => LearningChapterKind.Pdf,
        ChapterKind.Video => LearningChapterKind.Video,
        _ => throw new InvalidOperationException($"Chapter kind {kind} has no counterpart on the wire."),
    };
}

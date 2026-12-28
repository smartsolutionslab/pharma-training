using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Application;

/// <summary>Everything a learner's request for a chapter's media is refused with, each with its own code (#41).</summary>
public static class LearningMediaFailures
{
    public static ApiError ChapterNotFound(ChapterIdentifier id) => new LearningChapterNotFound(id);

    public static ApiError NoSessionOnVersion(ChapterIdentifier chapterId) => new NoSessionOnVersion(chapterId);

    public static ApiError HasNoMedia(ChapterIdentifier chapterId) => new ChapterHasNoMedia(chapterId);

    public static ApiError NotReady(ChapterIdentifier chapterId) => new ChapterMediaNotReady(chapterId);
}

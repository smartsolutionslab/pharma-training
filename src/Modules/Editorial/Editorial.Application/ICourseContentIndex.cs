using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.ContentIndexing;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;

/// <summary>
/// The module's index of published course content (#616 D7): what a course's published version says, cut into passages,
/// and a search over it that answers only from versions still published.
/// </summary>
public interface ICourseContentIndex
{
    /// <summary>Replaces every passage of the course with <paramref name="passages"/>; an empty list removes them.</summary>
    Task ReplaceCourseAsync(
        CourseId course,
        IReadOnlyList<CourseContentPassage> passages,
        CancellationToken cancellationToken);

    /// <summary>
    /// The passages nearest to the question among <paramref name="count"/> searched, nearest first, keeping only those
    /// whose version is still published and whose chapter still exists and is of
    /// <see cref="CourseContentPassages.IndexedKind"/> (#677): an answer can come back short, never stale and never
    /// with a PDF's text.
    /// </summary>
    Task<IReadOnlyList<FoundCourseContent>> SearchPublishedAsync(
        string question,
        int count,
        CancellationToken cancellationToken);
}

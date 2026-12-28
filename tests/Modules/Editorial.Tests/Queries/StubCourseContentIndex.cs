using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.ContentIndexing;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.Queries;

/// <summary>
/// Answers every search with <see cref="Hits"/> as given and keeps each search it was asked in <see cref="Searches"/>;
/// it replaces nothing.
/// </summary>
internal sealed class StubCourseContentIndex(IReadOnlyList<FoundCourseContent> hits) : ICourseContentIndex
{
    public IReadOnlyList<FoundCourseContent> Hits { get; } = hits;

    public List<(string Question, int Count)> Searches { get; } = [];

    public Task ReplaceCourseAsync(
        CourseIdentifier course,
        IReadOnlyList<CourseContentPassage> passages,
        CancellationToken cancellationToken) =>
        throw new InvalidOperationException("A search replaces nothing.");

    public Task<IReadOnlyList<FoundCourseContent>> SearchPublishedAsync(
        SearchQuestion question,
        SearchCount count,
        CancellationToken cancellationToken)
    {
        Searches.Add((question.Value, count.Value));
        return Task.FromResult(Hits);
    }
}

using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.ContentIndexing;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;

/// <summary>
/// Embeds nothing: keeps each replacement it was asked for in <see cref="Replacements"/>, then runs
/// <see cref="WhileReplacing"/> (a test changes the store there, as another writer would while the embeddings are made)
/// or throws <see cref="Failure"/> when a test set one. Searches find nothing.
/// </summary>
internal sealed class RecordingCourseContentIndex : ICourseContentIndex
{
    public List<(CourseIdentifier Course, IReadOnlyList<CourseContentPassage> Passages)> Replacements { get; } = [];

    public Action? WhileReplacing { get; set; }

    public Exception? Failure { get; set; }

    public Task ReplaceCourseAsync(
        CourseIdentifier course,
        IReadOnlyList<CourseContentPassage> passages,
        CancellationToken cancellationToken)
    {
        Replacements.Add((course, passages));
        WhileReplacing?.Invoke();
        if (Failure is not null) return Task.FromException(Failure);

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<FoundCourseContent>> SearchPublishedAsync(
        SearchQuestion question,
        SearchCount count,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<FoundCourseContent>>([]);
}

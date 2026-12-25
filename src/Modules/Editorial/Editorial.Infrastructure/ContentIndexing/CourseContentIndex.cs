using System.Globalization;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Rag;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.ContentIndexing;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Infrastructure.ContentIndexing;

/// <summary>
/// The module's index of published course content (#616 D7) over its own <c>embeddings</c> table: the text chapters of
/// published versions alone, never a PDF's extracted text (#677). A course's passages live under the key prefix
/// <c>course/{course:N}/</c>; a search keeps a passage only while its version is published and its chapter exists and
/// is of <see cref="CourseContentPassages.IndexedKind"/>, so a PDF passage stored before #677 is never served, and it
/// never searches again to make up for one it drops. A republish replaces each course's passages, removing such a one.
/// </summary>
[IndexesWhatEveryCallerMaySee("Only the text chapters of published course versions, never a PDF's extracted text: every signed-in user may read a published course's text chapters")]
public sealed partial class CourseContentIndex(
    EditorialDbContext context,
    ModuleVectorIndex<EditorialDbContext> index,
    ILogger<CourseContentIndex> logger) : ICourseContentIndex
{
    private const char Separator = '/';

    public Task ReplaceCourseAsync(
        CourseId course,
        IReadOnlyList<CourseContentPassage> passages,
        CancellationToken cancellationToken)
    {
        Ensure.That(course).IsNotNull();
        Ensure.That(passages).IsNotNull();

        return index.ReplaceAsync(
            PrefixOf(course),
            [.. passages.Select(passage => new IndexedText(passage.Key, passage.Text))],
            cancellationToken);
    }

    public async Task<IReadOnlyList<FoundCourseContent>> SearchPublishedAsync(
        string question,
        int count,
        CancellationToken cancellationToken)
    {
        Ensure.That(question).IsNotNullOrWhiteSpace();
        Ensure.That(count).AtLeast(1);

        List<(PassageKey Key, RetrievedPassage Passage)> retrieved = [];
        foreach (var passage in await index.SearchAsync(question, count, cancellationToken))
        {
            var key = PassageKey.Parse(passage.Key);
            if (!key.HasValue)
            {
                UnreadableKey(logger, passage.Key);
                continue;
            }

            retrieved.Add((key.Value, passage));
        }

        if (retrieved.Count == 0) return [];

        List<CourseVersionId> versions = [.. retrieved.Select(found => found.Key.Version).Distinct()];
        List<ChapterId> chapters = [.. retrieved.Select(found => found.Key.Chapter).Distinct()];
        var published = await context.Set<CourseVersion>()
            .AsNoTracking()
            .Where(version => versions.Contains(version.Id) && version.Status == CourseVersionStatus.Published)
            .SelectMany(version => version.Chapters
                .Where(chapter => chapters.Contains(chapter.Id) && chapter.Kind == CourseContentPassages.IndexedKind)
                .Select(chapter => new PublishedChapter(
                    version.Course,
                    version.Id,
                    chapter.Id,
                    version.Title,
                    chapter.Title)))
            .ToListAsync(cancellationToken);
        var titles = published.ToDictionary(chapter => (chapter.Version, chapter.Chapter));

        List<FoundCourseContent> found = [];
        foreach (var (key, passage) in retrieved)
        {
            if (!titles.TryGetValue((key.Version, key.Chapter), out var chapter)) continue;
            if (chapter.Course != key.Course) continue;

            var foundCourseContent = new FoundCourseContent(
                chapter.Course,
                chapter.Version,
                chapter.Chapter,
                chapter.CourseTitle,
                chapter.ChapterTitle,
                passage.Text,
                passage.Distance);
            found.Add(foundCourseContent);
        }

        return found;
    }

    private static string PrefixOf(CourseId course) =>
        string.Create(CultureInfo.InvariantCulture, $"course/{course.Value:N}/");

    [LoggerMessage(Level = LogLevel.Warning, Message = "An indexed course passage has a key that does not parse and is skipped: {Key}.")]
    private static partial void UnreadableKey(
        ILogger logger,
        string key);

    /// <summary>A published version's chapter a passage may come from, with the titles it has now.</summary>
    private sealed record PublishedChapter(
        CourseId Course,
        CourseVersionId Version,
        ChapterId Chapter,
        CourseTitle CourseTitle,
        ChapterTitle ChapterTitle);

    /// <summary>
    /// What a passage's key names (#616 D3): <c>course/{course:N}/version/{version:N}/chapter/{chapter:N}/{number}</c>.
    /// </summary>
    private sealed record PassageKey(
        CourseId Course,
        CourseVersionId Version,
        ChapterId Chapter)
    {
        public static Option<PassageKey> Parse(string key)
        {
            var parts = key.Split(Separator);
            if (parts is not ["course", var course, "version", var version, "chapter", var chapter, var number]
                || !int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var position)
                || position < 1
                || !TryParseId(course, out var courseId)
                || !TryParseId(version, out var versionId)
                || !TryParseId(chapter, out var chapterId))
            {
                return Option<PassageKey>.None;
            }

            var passageKey = new PassageKey(
                CourseId.From(courseId),
                CourseVersionId.From(versionId),
                ChapterId.From(chapterId));
            return Option<PassageKey>.Some(passageKey);
        }

        private static bool TryParseId(
            string text,
            out Guid id) => Guid.TryParseExact(text, "N", out id) && id != Guid.Empty;
    }
}

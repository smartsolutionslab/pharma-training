using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using SmartSolutionsLab.PharmaTraining.Integration.Tests;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Queries.GetCourseVersion;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Queries.ListCourseVersionReturns;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Queries.ListCourseVersions;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Queries.RequestChapterUpload;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Queries.RequestThumbnailUpload;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Infrastructure;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Infrastructure.Persistence;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;
using static SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions.CourseVersionBuilder;

namespace SmartSolutionsLab.PharmaTraining.Rag.Tests;

/// <summary>
/// Editorial's queries through their handlers and the module's store, on the editorial service's own migrated database:
/// what they answer is what the aggregate they were saved from maps to (#702), and what they read to answer it.
/// </summary>
public sealed class EditorialQueriesTests(ApplicationDatabase database) : IAsyncDisposable
{
    private readonly CommandWatch watch = new();
    private readonly FakeBlobUrls urls = new(new FakeTimeProvider());
    private readonly List<EditorialDbContext> contexts = [];

    private static PageSize Two =>
        PageSize.TryFrom(2, out var size) ? size : throw new InvalidOperationException("2 is not a page size.");

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_version_with_every_kind_of_chapter_is_read_as_its_aggregate_maps()
    {
        var version = await SavedWithEverythingAsync();

        var read = await ReadAsync(version.Id);

        read.ThumbnailUrl.ShouldNotBeNull();
        read.Chapters.Select(chapter => chapter.Kind).ShouldBe(
            [EditorialChapterKind.Text, EditorialChapterKind.Pdf, EditorialChapterKind.Pdf, EditorialChapterKind.Video]);
        read.Chapters.Select(chapter => chapter.PdfText).ShouldBe(
            [null, EditorialPdfText.Truncated, EditorialPdfText.NoText, null]);
        read.Questions.Select(question => question.Review).ShouldBe(
            [EditorialQuestionReview.Unreviewed, EditorialQuestionReview.Approved]);
        ShouldBeTheSame(read, version.ToDto(read.ThumbnailUrl));
    }

    [Fact]
    public async Task An_empty_draft_is_read_as_its_aggregate_maps()
    {
        var version = Draft();
        await SaveAsync(version);

        var read = await ReadAsync(version.Id);

        read.Chapters.ShouldBeEmpty();
        read.Questions.ShouldBeEmpty();
        read.Description.ShouldBeNull();
        read.ThumbnailUrl.ShouldBeNull();
        ShouldBeTheSame(read, version.ToDto());
    }

    /// <summary>The positions answered are the stored ones, counted from 1 without a gap, whatever moved or went.</summary>
    [Fact]
    public async Task The_positions_after_a_reorder_and_a_removal_are_the_stored_ones_counted_from_one()
    {
        var stored = await SavedWithEverythingAsync();
        await using (var context = NewContext())
        {
            var version = await new CourseVersionStore(context).FindForUpdateAsync(stored.Id, CancellationToken);
            version.ShouldNotBeNull();
            List<ChapterIdentifier> reversed = [.. version.Chapters.Select(chapter => chapter.Id).Reverse()];
            (version.ReorderChapters(reversed) is Unit).ShouldBeTrue();
            (version.RemoveChapter(reversed[1]) is Unit).ShouldBeTrue();
            (version.RemoveQuestion(version.Questions[0].Id) is Unit).ShouldBeTrue();
            await context.SaveChangesAsync(CancellationToken);
            stored = version;
        }

        var read = await ReadAsync(stored.Id);

        read.Chapters.Select(chapter => chapter.Position).ShouldBe([1, 2, 3]);
        read.Questions.Select(question => question.Position).ShouldBe([1]);
        ShouldBeTheSame(read, stored.ToDto(read.ThumbnailUrl));
        await using var plain = NewContext();
        var id = stored.Id.Value;
        var chapters = await plain.Database.SqlQuery<Guid>(
            $"""
            SELECT id AS "Value" FROM editorial.course_version_chapters
            WHERE course_version_id = {id} ORDER BY position
            """).ToListAsync(CancellationToken);
        var positions = await plain.Database.SqlQuery<int>(
            $"""
            SELECT position AS "Value" FROM editorial.course_version_chapters
            WHERE course_version_id = {id} ORDER BY position
            """).ToListAsync(CancellationToken);
        read.Chapters.Select(chapter => chapter.Id).ShouldBe(chapters);
        read.Chapters.Select(chapter => chapter.Position).ShouldBe(positions);
    }

    /// <summary>A PDF chapter recorded before #157 has no extraction stored; it is read as one without text.</summary>
    [Fact]
    public async Task A_pdf_chapter_without_a_stored_extraction_is_read_as_one_without_text()
    {
        var version = await SavedWithEverythingAsync();
        await using var plain = NewContext();
        await plain.Database.ExecuteSqlAsync(
            $"""
            UPDATE editorial.course_version_chapters SET pdf_text_extraction = NULL, pdf_text = NULL
            WHERE course_version_id = {version.Id.Value}
            """,
            CancellationToken);

        var read = await ReadAsync(version.Id);

        read.Chapters.Select(chapter => chapter.PdfText).ShouldBe(
            [null, EditorialPdfText.NoText, EditorialPdfText.NoText, null]);
    }

    /// <summary>
    /// A question and its options changed and committed between the read's queries show in neither (#170). The same with a
    /// locked table through the running service: <c>EditorialSnapshotRacesTests</c>.
    /// </summary>
    [Fact]
    public async Task A_version_changed_between_the_queries_of_its_read_is_read_as_one_snapshot()
    {
        var version = await SavedWithEverythingAsync();
        var changed = false;
        watch.BeforeReading = ("course_version_answer_options", ChangeAsync);

        var read = await ReadAsync(version.Id);

        changed.ShouldBeTrue("the change never landed, so this proved nothing");
        ShouldBeTheSame(read, version.ToDto(read.ThumbnailUrl));

        async Task ChangeAsync()
        {
            await using var other = NewContext(watched: false);
            await other.Database.ExecuteSqlAsync(
                $"""
                UPDATE editorial.course_version_answer_options SET text = 'Geändert' WHERE question_id IN
                    (SELECT id FROM editorial.course_version_questions WHERE course_version_id = {version.Id.Value});
                UPDATE editorial.course_version_questions SET text = 'Geändert' WHERE course_version_id = {version.Id.Value};
                """,
                CancellationToken);
            changed = true;
        }
    }

    [Fact]
    public async Task A_read_never_selects_a_pdfs_extracted_text()
    {
        var version = await SavedWithEverythingAsync();
        watch.Commands.Clear();

        await ReadAsync(version.Id);

        ShouldRead("course_version_chapters");
        ColumnsRead().ShouldContain("pdf_text_extraction");
        ColumnsRead().ShouldNotContain("pdf_text");
    }

    [Fact]
    public async Task The_versions_of_a_status_are_listed_as_their_aggregates_map_by_title_then_newest_number()
    {
        // A title of its own first in the list, whatever the other tests store.
        var title = $"!{Guid.CreateVersion7()}";
        var published = Published(title);
        var other = Published($"{title} B");
        var next = NextInReview(published);
        await SaveAsync(other, published, next, Draft($"{title} A"));

        var all = await ListAsync(null, 1);
        var second = await ListAsync(null, 2);
        var onlyPublished = await ListAsync(CourseVersionStatus.Published, 1);

        ShouldBeTheSame(all.Items, [next.ToSummaryDto(), published.ToSummaryDto()]);
        second.Items[1].Title.ShouldBe($"{title} B");
        ShouldBeTheSame(second.Items[1], other.ToSummaryDto());
        ShouldBeTheSame(onlyPublished.Items, [published.ToSummaryDto(), other.ToSummaryDto()]);
        (all.Page, all.PageSize, second.Page).ShouldBe((1, 2, 2));
        all.TotalCount.ShouldBeGreaterThanOrEqualTo(4);
        onlyPublished.TotalCount.ShouldBeLessThan(all.TotalCount);
    }

    [Fact]
    public async Task A_versions_returns_are_listed_as_their_records_map_newest_first()
    {
        var version = InReview();
        var missing = ReturnReason.From("Quelle fehlt.");
        var ambiguous = ReturnReason.From("Frage 1 ist mehrdeutig.");
        var first = version.ReturnToDraft(Reviewer, ReviewersName, missing, Now).ShouldSucceed();
        (version.SubmitForReview(Author) is Unit).ShouldBeTrue();
        var later = Timestamp.From(Now.Value.AddHours(1));
        var second = version.ReturnToDraft(Reviewer, null, ambiguous, later).ShouldSucceed();
        await SaveAsync(version, first, second);

        var listed = await ReturnsAsync(version.Id, 1);
        var beyond = await ReturnsAsync(version.Id, 2);
        var unknown = await ReturnsAsync(CourseVersionIdentifier.New(), 1);

        ShouldBeTheSame(listed.ShouldSucceed().Items, [second.ToDto(), first.ToDto()]);
        listed.ShouldSucceed().TotalCount.ShouldBe(2);
        beyond.ShouldSucceed().Items.ShouldBeEmpty();
        beyond.ShouldSucceed().TotalCount.ShouldBe(2);
        unknown.Value.ShouldBeAssignableTo<ApiError>().ShouldNotBeNull().Code.ShouldBe("editorial.course-version-not-found");
    }

    [Fact]
    public async Task An_upload_is_signed_for_a_stored_draft_and_refused_for_any_other_version()
    {
        var draft = await SavedWithEverythingAsync();
        var published = Published();
        await SaveAsync(published);

        (await RequestChapterAsync(draft.Id)).Value.ShouldBeOfType<EditorialChapterUploadDto>();
        (await RequestThumbnailAsync(draft.Id)).Value.ShouldBeOfType<EditorialThumbnailUploadDto>();
        CodeOf((await RequestChapterAsync(published.Id)).Value).ShouldBe("editorial.not-a-draft");
        CodeOf((await RequestThumbnailAsync(published.Id)).Value).ShouldBe("editorial.not-a-draft");
        CodeOf((await RequestChapterAsync(CourseVersionIdentifier.New())).Value).ShouldBe("editorial.course-version-not-found");
    }

    [Fact]
    public async Task A_request_for_an_upload_reads_the_version_without_its_content()
    {
        var draft = await SavedWithEverythingAsync();
        watch.Commands.Clear();

        await RequestChapterAsync(draft.Id);
        await RequestThumbnailAsync(draft.Id);

        ShouldRead("course_versions");
        ShouldNotRead("course_version_chapters");
        ShouldNotRead("course_version_questions");
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var context in contexts)
        {
            await context.DisposeAsync();
        }
    }

    /// <summary>By their JSON: a record compares its lists by reference.</summary>
    private static void ShouldBeTheSame<TDto>(
        TDto read,
        TDto expected) =>
        JsonSerializer.Serialize(read).ShouldBe(JsonSerializer.Serialize(expected));

    private static Page PageOf(int value) =>
        Page.TryFrom(value, out var page) ? page : throw new InvalidOperationException($"{value} is not a page.");

    private static string? CodeOf(object? result) => (result as ApiError)?.Code;

    private void ShouldRead(string table) =>
        watch.Commands.ShouldContain(command => command.Contains(table, StringComparison.Ordinal));

    private void ShouldNotRead(string table) =>
        watch.Commands.ShouldNotContain(command => command.Contains(table, StringComparison.Ordinal));

    /// <summary>The last part of every name the commands hold, so <c>pdf_text</c> is not found in <c>pdf_text_extraction</c>.</summary>
    private HashSet<string> ColumnsRead() =>
        [.. watch.Commands.SelectMany(command => command.Split(' ', ',', '.', '(', ')', '\n', '\r'))];

    private async Task<EditorialCourseVersionDto> ReadAsync(CourseVersionIdentifier id)
    {
        var handler = new GetCourseVersionHandler(Store(), urls, NullLogger<GetCourseVersionHandler>.Instance);
        return (await handler.HandleAsync(new GetCourseVersion(id), CancellationToken)).ShouldSucceed();
    }

    private async Task<PagedResult<EditorialCourseVersionSummaryDto>> ListAsync(
        CourseVersionStatus? status,
        int page)
    {
        var query = new ListCourseVersions(status, PageOf(page), Two);
        return (await new ListCourseVersionsHandler(Store()).HandleAsync(query, CancellationToken)).ShouldSucceed();
    }

    private Task<Result<PagedResult<EditorialCourseVersionReturnDto>>> ReturnsAsync(
        CourseVersionIdentifier version,
        int page)
    {
        var query = new ListCourseVersionReturns(version, PageOf(page), Two);
        return new ListCourseVersionReturnsHandler(Store()).HandleAsync(query, CancellationToken);
    }

    private Task<Result<EditorialChapterUploadDto>> RequestChapterAsync(CourseVersionIdentifier version) =>
        new RequestChapterUploadHandler(Store(), urls).HandleAsync(
            new RequestChapterUpload(version, EditorialChapterKind.Pdf),
            CancellationToken);

    private Task<Result<EditorialThumbnailUploadDto>> RequestThumbnailAsync(CourseVersionIdentifier version) =>
        new RequestThumbnailUploadHandler(Store(), urls).HandleAsync(
            new RequestThumbnailUpload(version, ThumbnailType.Png),
            CancellationToken);

    /// <summary>A draft with a description, a thumbnail, a chapter of each kind, and an unreviewed and an approved question.</summary>
    private async Task<CourseVersion> SavedWithEverythingAsync()
    {
        var version = DraftWithChapter(out var text);
        var noText = Chapter.OfPdf(
            ChapterIdentifier.New(),
            ChapterTitle.From("Gescanntes Merkblatt"),
            BlobReference.From($"chapters/{Guid.CreateVersion7()}.pdf"),
            PdfTextExtraction.NoText,
            null);
        var pdf = Chapter.OfPdf(
            ChapterIdentifier.New(),
            ChapterTitle.From("Merkblatt"),
            BlobReference.From($"chapters/{Guid.CreateVersion7()}.pdf"),
            PdfTextExtraction.Truncated,
            PdfText.From("Lagerung getrennt."));
        var video = Chapter.OfVideo(
            ChapterIdentifier.New(),
            ChapterTitle.From("Einweisung"),
            BlobReference.From($"chapters/{Guid.CreateVersion7()}.mp4"),
            VideoDuration.From(90));
        foreach (var chapter in new[] { noText, video, pdf })
        {
            (version.AddChapter(chapter) is ChapterIdentifier).ShouldBeTrue();
        }

        (version.ReorderChapters([text, pdf.Id, noText.Id, video.Id]) is Unit).ShouldBeTrue();
        (version.AddQuestion(
            QuestionIdentifier.New(),
            SingleChoice(text),
            AnswerOptionIdentifier.New) is QuestionIdentifier).ShouldBeTrue();
        var approved = version.AddQuestion(
            QuestionIdentifier.New(),
            SingleChoice(pdf.Id),
            AnswerOptionIdentifier.New).ShouldSucceed();
        (version.ApproveQuestion(approved, Approver, ApproversName, Now) is Unit).ShouldBeTrue();
        (version.Describe(DefaultDescription) is Unit).ShouldBeTrue();
        var thumbnail = ThumbnailUploads.NameFor(version.Id, ThumbnailType.Png);
        (version.SetThumbnail(BlobReference.From(thumbnail.Value)) is Unit).ShouldBeTrue();
        await SaveAsync(version);
        return version;
    }

    private async Task SaveAsync(params object[] entities)
    {
        await using var context = NewContext();
        context.AddRange(entities);
        await context.SaveChangesAsync(CancellationToken);
    }

    private CourseVersionStore Store()
    {
        var context = NewContext();
        contexts.Add(context);
        return new CourseVersionStore(context);
    }

    private EditorialDbContext NewContext(bool watched = true)
    {
        var options = new DbContextOptionsBuilder<EditorialDbContext>().UseNpgsql(database.ServiceDatabases["editorial"]);
        if (watched)
        {
            options.AddInterceptors(watch);
        }

        return new EditorialDbContext(options.Options, NoReactions.Dependencies());
    }
}

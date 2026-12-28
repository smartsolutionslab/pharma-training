using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using System.Net;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.AddFileChapter;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.AddTextChapter;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.RemoveChapter;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.ReorderChapters;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.ReplaceFileChapter;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.ReplaceTextChapter;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using static SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions.CourseVersionBuilder;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;

/// <summary>A change whose version another save changed since it was loaded is refused as a conflict, not a fault.</summary>
public class LostRaceTests
{
    private readonly InMemoryCourseVersionStore store = new();
    private readonly IEditorialUnitOfWork lostRace = Substitute.For<IEditorialUnitOfWork>();
    private readonly CourseVersion version;
    private readonly ChapterIdentifier chapter;

    public LostRaceTests()
    {
        version = DraftWithChapter(out chapter);
        store.Stored.Add(version);
        lostRace.TryCommitAsync(Arg.Any<CancellationToken>()).Returns(LostRaces.VersionMovedOn());
    }

    [Fact]
    public async Task An_added_chapter_that_lost_the_race_is_told_the_version_changed()
    {
        var added = await new AddTextChapterHandler(store, lostRace)
            .HandleAsync(
                new AddTextChapter(version.Id, ChapterTitle.From("Neu"), MarkdownText.From("Neu.")),
                TestContext.Current.CancellationToken);

        ShouldBeChanged(added.ShouldBeRefused());
    }

    [Fact]
    public async Task A_replaced_chapter_that_lost_the_race_is_told_the_version_changed()
    {
        var replaceTextChapter = new ReplaceTextChapter(
            version.Id,
            chapter,
            ChapterTitle.From("Neu"),
            MarkdownText.From("Neu."),
            Author);
        var replaced = await new ReplaceTextChapterHandler(store, lostRace)
            .HandleAsync(replaceTextChapter, TestContext.Current.CancellationToken);

        ShouldBeChanged(replaced.ShouldBeRefused());
    }

    [Fact]
    public async Task An_added_file_chapter_that_lost_the_race_is_told_the_version_changed()
    {
        var blobs = new InMemoryStoredBlobs();
        var file = AddFileChapterTests.IssuedName(version.Id, ".pdf");
        blobs.Upload(file, "application/pdf", 1024);

        var addFileChapter = new AddFileChapter(
            version.Id,
            ChapterTitle.From("Neu"),
            ChapterKind.Pdf,
            BlobReference.From(file),
            null);
        var added = await new AddFileChapterHandler(store, lostRace, blobs, new FakePdfTextExtractor())
            .HandleAsync(addFileChapter, TestContext.Current.CancellationToken);

        (added is ApiError).ShouldBeTrue();
        ShouldBeChanged(added.ShouldBeRefused());
    }

    [Fact]
    public async Task A_replaced_file_chapter_that_lost_the_race_is_told_the_version_changed()
    {
        var blobs = new InMemoryStoredBlobs();
        var file = AddFileChapterTests.IssuedName(version.Id, ".mp4");
        blobs.Upload(file, "video/mp4", 1024);

        var replaceFileChapter = new ReplaceFileChapter(
            version.Id,
            chapter,
            ChapterTitle.From("Neu"),
            ChapterKind.Video,
            BlobReference.From(file),
            VideoDuration.From(90),
            Author);
        var replaced = await new ReplaceFileChapterHandler(store, lostRace, blobs, new FakePdfTextExtractor())
            .HandleAsync(replaceFileChapter, TestContext.Current.CancellationToken);

        (replaced is ApiError).ShouldBeTrue();
        ShouldBeChanged(replaced.ShouldBeRefused());
    }

    [Fact]
    public async Task A_removed_chapter_that_lost_the_race_is_told_the_version_changed()
    {
        var removed = await new RemoveChapterHandler(store, lostRace)
            .HandleAsync(new RemoveChapter(version.Id, chapter), TestContext.Current.CancellationToken);

        ShouldBeChanged(removed.ShouldBeRefused());
    }

    [Fact]
    public async Task An_order_that_lost_the_race_is_told_the_version_changed()
    {
        var reordered = await new ReorderChaptersHandler(store, lostRace)
            .HandleAsync(new ReorderChapters(version.Id, [chapter]), TestContext.Current.CancellationToken);

        ShouldBeChanged(reordered.ShouldBeRefused());
    }

    private void ShouldBeChanged(ApiError error)
    {
        error.ShouldBe(new CourseVersionChanged(version.Id.Value));
        error.Code.ShouldBe("editorial.course-version-changed");
        error.Status.ShouldBe(HttpStatusCode.Conflict);
    }
}

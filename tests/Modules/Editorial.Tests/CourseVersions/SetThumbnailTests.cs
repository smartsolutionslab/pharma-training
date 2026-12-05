using System.Net;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.SetThumbnail;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using static SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions.CourseVersionBuilder;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;

/// <summary>
/// #503: a draft takes as its thumbnail only a name issued for its thumbnails, under which a PNG, JPEG or WebP image of at
/// most 2 MiB was uploaded; anything else is refused before anything is saved.
/// </summary>
public class SetThumbnailTests
{
    private static readonly byte[] PngStart = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52];

    private readonly InMemoryCourseVersionStore store = new();
    private readonly InMemoryStoredBlobs blobs = new();

    [Fact]
    public async Task A_png_uploaded_for_the_draft_becomes_its_thumbnail_and_is_saved()
    {
        var version = Draft();
        store.Stored.Add(version);
        var file = CourseVersionThumbnailTests.ThumbnailOf(version, ".png");
        blobs.Upload(file.Value, "image/png", 1024, content: PngStart);

        var set = await Handler().HandleAsync(
            new SetThumbnail(version.Id, file),
            TestContext.Current.CancellationToken);

        set.IsSuccess.ShouldBeTrue(set.IsFailure ? set.Error.Code : string.Empty);
        version.Thumbnail.ShouldBe(file);
        store.Commits.ShouldBe(1);
    }

    [Fact]
    public async Task A_chapters_file_name_is_an_invalid_thumbnail_file_and_the_storage_is_not_asked()
    {
        var version = Draft();
        store.Stored.Add(version);
        var file = AddFileChapterTests.IssuedName(version.Id, ".pdf");
        blobs.Upload(file, "application/pdf", 1024);

        var set = await Handler().HandleAsync(
            new SetThumbnail(version.Id, BlobReference.From(file)),
            TestContext.Current.CancellationToken);

        AddFileChapterTests.ShouldBeRefused(
            set.IsFailure ? set.Error : null,
            "editorial.invalid-thumbnail-file",
            HttpStatusCode.BadRequest);
        blobs.Lookups.ShouldBe(0);
        version.Thumbnail.ShouldBeNull();
        store.Commits.ShouldBe(0);
    }

    [Fact]
    public async Task A_name_issued_for_another_versions_thumbnails_is_an_invalid_thumbnail_file()
    {
        var version = Draft();
        var other = Draft();
        store.Stored.AddRange([version, other]);
        var file = CourseVersionThumbnailTests.ThumbnailOf(other, ".png");
        blobs.Upload(file.Value, "image/png", 1024, content: PngStart);

        var set = await Handler().HandleAsync(
            new SetThumbnail(version.Id, file),
            TestContext.Current.CancellationToken);

        AddFileChapterTests.ShouldBeRefused(
            set.IsFailure ? set.Error : null,
            "editorial.invalid-thumbnail-file",
            HttpStatusCode.BadRequest);
        version.Thumbnail.ShouldBeNull();
        store.Commits.ShouldBe(0);
    }

    [Fact]
    public async Task A_version_that_does_not_exist_is_not_found()
    {
        var id = CourseVersionId.New();
        var file = BlobReference.From($"course-versions/{id.Value:D}/thumbnails/{Guid.CreateVersion7():D}.png");

        var set = await Handler().HandleAsync(new SetThumbnail(id, file), TestContext.Current.CancellationToken);

        AddFileChapterTests.ShouldBeRefused(
            set.IsFailure ? set.Error : null,
            "editorial.course-version-not-found",
            HttpStatusCode.NotFound);
        store.Commits.ShouldBe(0);
    }

    [Fact]
    public async Task A_name_issued_but_never_uploaded_is_an_upload_not_found()
    {
        var version = Draft();
        store.Stored.Add(version);

        var set = await Handler().HandleAsync(
            new SetThumbnail(version.Id, CourseVersionThumbnailTests.ThumbnailOf(version, ".png")),
            TestContext.Current.CancellationToken);

        AddFileChapterTests.ShouldBeRefused(
            set.IsFailure ? set.Error : null,
            "editorial.upload-not-found",
            HttpStatusCode.Conflict);
        version.Thumbnail.ShouldBeNull();
        store.Commits.ShouldBe(0);
    }

    [Fact]
    public async Task A_pdf_uploaded_as_a_png_is_not_accepted()
    {
        var version = Draft();
        store.Stored.Add(version);
        var file = CourseVersionThumbnailTests.ThumbnailOf(version, ".png");
        blobs.Upload(file.Value, "image/png", 1024, content: InMemoryStoredBlobs.PdfStart);

        var set = await Handler().HandleAsync(
            new SetThumbnail(version.Id, file),
            TestContext.Current.CancellationToken);

        AddFileChapterTests.ShouldBeRefused(
            set.IsFailure ? set.Error : null,
            "editorial.thumbnail-not-accepted",
            HttpStatusCode.BadRequest);
        version.Thumbnail.ShouldBeNull();
        store.Commits.ShouldBe(0);
    }

    [Fact]
    public async Task A_version_in_review_takes_no_thumbnail()
    {
        var version = InReview();
        store.Stored.Add(version);
        var file = CourseVersionThumbnailTests.ThumbnailOf(version, ".png");
        blobs.Upload(file.Value, "image/png", 1024, content: PngStart);

        var set = await Handler().HandleAsync(
            new SetThumbnail(version.Id, file),
            TestContext.Current.CancellationToken);

        AddFileChapterTests.ShouldBeRefused(
            set.IsFailure ? set.Error : null,
            "editorial.not-a-draft",
            HttpStatusCode.Conflict);
        version.Thumbnail.ShouldBeNull();
        store.Commits.ShouldBe(0);
    }

    [Fact]
    public async Task A_thumbnail_that_lost_the_race_is_told_the_version_changed()
    {
        var version = Draft();
        store.Stored.Add(version);
        var file = CourseVersionThumbnailTests.ThumbnailOf(version, ".png");
        blobs.Upload(file.Value, "image/png", 1024, content: PngStart);
        var lostRace = Substitute.For<IEditorialUnitOfWork>();
        lostRace.TryCommitAsync(Arg.Any<CancellationToken>()).Returns(Failure(LostRaces.VersionMovedOn()));

        var set = await new SetThumbnailHandler(store, lostRace, blobs).HandleAsync(
            new SetThumbnail(version.Id, file),
            TestContext.Current.CancellationToken);

        AddFileChapterTests.ShouldBeRefused(
            set.IsFailure ? set.Error : null,
            "editorial.course-version-changed",
            HttpStatusCode.Conflict);
    }

    private SetThumbnailHandler Handler() => new(store, store, blobs);
}

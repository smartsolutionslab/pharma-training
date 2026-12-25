using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Contracts;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.PublishCourseVersion;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using static SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions.CourseVersionBuilder;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;

/// <summary>
/// #503, #553: publishing announces the version as V3 with its description, then its test as V2, its files and its
/// thumbnail, in that order and in one unit of work; never as V1, V2 or test definition V1. The thumbnail's read URL is signed for fifteen minutes as an
/// attachment of its type, before the first publish; a version without a thumbnail releases none, and a refused publish
/// signs nothing.
/// </summary>
public class PublishCourseDetailsTests
{
    private const string Text = "Hygiene in der Apotheke: Hände, Flächen, Geräte.";

    private static readonly DateTimeOffset Start = new(2027, 4, 1, 10, 15, 0, TimeSpan.Zero);

    private readonly InMemoryCourseVersionStore store = new();
    private readonly FakeTimeProvider time;
    private readonly FakeBlobUrls urls;
    private readonly InMemoryBlobWrites writes = new();

    public PublishCourseDetailsTests()
    {
        time = new FakeTimeProvider(Start);
        urls = new FakeBlobUrls(time);
    }

    [Fact]
    public async Task A_version_with_a_thumbnail_is_announced_as_v3_its_test_and_its_thumbnail_in_that_order_in_one_commit()
    {
        var version = InReviewWithDetails(".png", out var thumbnail);
        store.Stored.Add(version);

        var published = await Handler(ReviewSettings.Default).HandleAsync(
            new PublishCourseVersion(version.Id, Reviewer),
            TestContext.Current.CancellationToken);

        published.IsSuccess.ShouldBeTrue(published.IsFailure ? published.Error.Code : string.Empty);
        store.Published.Where(announced => announced is not CourseContentIndexRequestedV1).Select(announced => announced.GetType()).ShouldBe(
        [
            typeof(CourseVersionPublishedV3),
            typeof(TestDefinitionPublishedV2),
            typeof(CourseThumbnailReleasedV1),
        ]);
        store.PublishedPerCommit.ShouldHaveSingleItem().Count(announced => announced is not CourseContentIndexRequestedV1).ShouldBe(3);
        var announced = store.Published.OfType<CourseVersionPublishedV3>().ShouldHaveSingleItem();
        announced.CourseVersionId.ShouldBe(version.Id.Value);
        announced.Description.ShouldBe(Text);
        var lifetime = BlobUrlLifetime.From(BlobUrlLifetime.Maximum);
        var name = BlobName.From(thumbnail.Value);
        urls.ReadsBesideContent.ShouldBe([(name, lifetime, BlobReadHeaders.Attachment("image/png"))]);
        var expected = new CourseThumbnailReleasedV1(
            version.Id.Value,
            ThumbnailTypeV1.Png,
            urls.UrlFor(name, lifetime, "r").Url,
            Start.AddMinutes(15));
        store.Published.OfType<CourseThumbnailReleasedV1>().ShouldHaveSingleItem().ShouldBe(expected);
    }

    [Theory]
    [InlineData(".jpg", "image/jpeg", ThumbnailTypeV1.Jpeg)]
    [InlineData(".webp", "image/webp", ThumbnailTypeV1.Webp)]
    public async Task A_thumbnail_is_signed_and_released_as_its_own_type(
        string extension,
        string contentType,
        ThumbnailTypeV1 type)
    {
        var version = InReviewWithDetails(extension, out var thumbnail);
        store.Stored.Add(version);

        var published = await Handler(ReviewSettings.Default).HandleAsync(
            new PublishCourseVersion(version.Id, Reviewer),
            TestContext.Current.CancellationToken);

        published.IsSuccess.ShouldBeTrue(published.IsFailure ? published.Error.Code : string.Empty);
        urls.ReadsBesideContent.ShouldHaveSingleItem().Headers.ShouldBe(BlobReadHeaders.Attachment(contentType));
        urls.ReadsBesideContent.ShouldHaveSingleItem().Name.ShouldBe(BlobName.From(thumbnail.Value));
        store.Published.OfType<CourseThumbnailReleasedV1>().ShouldHaveSingleItem().Type.ShouldBe(type);
    }

    [Fact]
    public async Task A_version_with_files_and_a_thumbnail_releases_its_files_before_its_thumbnail()
    {
        var version = DraftWithChapter(out var text);
        version.AddChapter(Chapter.OfPdf(
            ChapterId.New(),
            ChapterTitle.From("Merkblatt"),
            BlobReference.From($"course-versions/{version.Id.Value:D}/{Guid.CreateVersion7():D}.pdf"),
            PdfTextExtraction.NoText,
            null)).IsSuccess.ShouldBeTrue();
        ReadyWithDetails(version, text, ".png", out _);
        store.Stored.Add(version);

        var published = await Handler(ReviewSettings.Default).HandleAsync(
            new PublishCourseVersion(version.Id, Reviewer),
            TestContext.Current.CancellationToken);

        published.IsSuccess.ShouldBeTrue(published.IsFailure ? published.Error.Code : string.Empty);
        store.Published.Where(announced => announced is not CourseContentIndexRequestedV1).Select(announced => announced.GetType()).ShouldBe(
        [
            typeof(CourseVersionPublishedV3),
            typeof(TestDefinitionPublishedV2),
            typeof(ChapterFilesReleasedV1),
            typeof(CourseThumbnailReleasedV1),
        ]);
    }

    [Fact]
    public async Task A_version_without_a_thumbnail_releases_none_and_signs_nothing()
    {
        var version = DraftWithChapter(out var text);
        ReadyWithDetails(version, text, extension: null, out _);
        store.Stored.Add(version);

        var published = await Handler(ReviewSettings.Default).HandleAsync(
            new PublishCourseVersion(version.Id, Reviewer),
            TestContext.Current.CancellationToken);

        published.IsSuccess.ShouldBeTrue(published.IsFailure ? published.Error.Code : string.Empty);
        store.Published.Where(announced => announced is not CourseContentIndexRequestedV1).Select(announced => announced.GetType()).ShouldBe(
        [
            typeof(CourseVersionPublishedV3),
            typeof(TestDefinitionPublishedV2),
        ]);
        urls.ReadsBesideContent.ShouldBeEmpty();
    }

    /// <summary>The thumbnail's URL is signed before the first publish opens the outbox's transaction, as the files' are.</summary>
    [Fact]
    public async Task The_thumbnails_read_url_is_signed_before_the_first_event_is_published()
    {
        var version = InReviewWithDetails(".png", out _);
        store.Stored.Add(version);
        List<string> calls = [];
        var signer = Substitute.For<IBlobUrls>();
        signer.CreateReadUrlAsync(
            Arg.Any<BlobName>(),
            Arg.Any<BlobUrlLifetime>(),
            Arg.Any<BlobReadHeaders>(),
            Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                calls.Add("sign");
                return urls.UrlFor(call.Arg<BlobName>(), call.Arg<BlobUrlLifetime>(), "r");
            });
        var unitOfWork = Substitute.For<IEditorialUnitOfWork>();
        unitOfWork.When(work => work.PublishAsync(Arg.Any<IntegrationEvent>())).Do(_ => calls.Add("publish"));
        unitOfWork.TryCommitAsync(Arg.Any<CancellationToken>()).Returns(Success(Unit.Value));

        var published = await new PublishCourseVersionHandler(
            store,
            unitOfWork,
            signer,
            new InMemoryBlobWrites(),
            ReviewSettings.Default,
            time,
            NullLogger<PublishCourseVersionHandler>.Instance)
            .HandleAsync(new PublishCourseVersion(version.Id, Reviewer), TestContext.Current.CancellationToken);

        published.IsSuccess.ShouldBeTrue(published.IsFailure ? published.Error.Code : string.Empty);
        calls.ShouldBe(
            ["sign", "sign", "sign", "publish", "publish", "publish", "publish"],
            "the thumbnail's, the content's and the test definition's URLs, then V3, the test as V2, the thumbnail and the index request");
    }

    /// <summary>A read URL is a bearer credential: a refused publish signs none and releases no thumbnail.</summary>
    [Fact]
    public async Task A_refused_publish_signs_and_releases_nothing()
    {
        var version = InReviewWithDetails(".png", out _);
        store.Stored.Add(version);

        var published = await Handler(new ReviewSettings { Policy = ReviewPolicy.FourEyes }).HandleAsync(
            new PublishCourseVersion(version.Id, Author),
            TestContext.Current.CancellationToken);

        published.Error.Code.ShouldBe("editorial.four-eyes");
        urls.Reads.ShouldBeEmpty();
        store.Published.ShouldBeEmpty();
        store.Commits.ShouldBe(0);
    }

    /// <summary>A version with one text chapter, one approved question, a description and, unless the extension is null, a thumbnail of that type, submitted by the author.</summary>
    internal static CourseVersion InReviewWithDetails(
        string extension,
        out BlobReference thumbnail)
    {
        var version = DraftWithChapter(out var chapter);
        ReadyWithDetails(version, chapter, extension, out var set);
        thumbnail = set ?? throw new InvalidOperationException("A thumbnail was asked for.");
        return version;
    }

    private static void ReadyWithDetails(
        CourseVersion version,
        ChapterId chapter,
        string? extension,
        out BlobReference? thumbnail)
    {
        version.SetBlueprint(
            new TestBlueprint(QuestionCount.From(1), ScorePercent.From(80), RecurrenceInterval.Yearly),
            Author).IsSuccess.ShouldBeTrue();
        var question = version.AddQuestion(QuestionId.New(), SingleChoice(chapter), AnswerOptionId.New).Value;
        version.ApproveQuestion(question, Author, AuthorsName, Now).IsSuccess.ShouldBeTrue();
        version.Describe(CourseDescription.From(Text)).IsSuccess.ShouldBeTrue();
        thumbnail = extension is null ? null : CourseVersionThumbnailTests.ThumbnailOf(version, extension);
        if (thumbnail is not null)
        {
            version.SetThumbnail(thumbnail).IsSuccess.ShouldBeTrue();
        }

        version.SubmitForReview(Author).IsSuccess.ShouldBeTrue();
    }

    private PublishCourseVersionHandler Handler(ReviewSettings review) => new(
        store,
        store,
        urls,
        writes,
        review,
        time,
        NullLogger<PublishCourseVersionHandler>.Instance);
}

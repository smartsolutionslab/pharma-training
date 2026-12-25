using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.PublishCourseVersion;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.RepublishCourseVersions;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using static SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions.CourseVersionBuilder;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;

/// <summary>
/// #503, #553: a republish (ADR 0019) sends every published version's <see cref="CourseVersionPublishedV3"/>, never V1 or V2, and
/// each one's thumbnail again in a <see cref="CourseThumbnailReleasedV1"/> with a URL signed when it runs, and counts the
/// releases it sent. A version published before #503 has no description and goes out with none.
/// </summary>
public class RepublishCourseDetailsTests
{
    private static readonly DateTimeOffset Start = new(2027, 5, 3, 7, 30, 0, TimeSpan.Zero);

    private readonly InMemoryCourseVersionStore store = new();
    private readonly FakeTimeProvider time = new(Start);
    private readonly FakeBlobUrls publishUrls;
    private readonly FakeBlobUrls urls;
    private readonly InMemoryBlobWrites writes = new();

    public RepublishCourseDetailsTests()
    {
        publishUrls = new FakeBlobUrls(time);
        urls = new FakeBlobUrls(time);
    }

    [Fact]
    public async Task Every_published_version_is_announced_again_as_v3_then_its_test_then_its_thumbnail()
    {
        var version = PublishCourseDetailsTests.InReviewWithDetails(".png", out var thumbnail);
        await PublishAsync(version);
        var before = store.Published.Count;
        time.Advance(TimeSpan.FromHours(1));

        var republished = await RepublishAsync();

        (republished is EditorialRepublishedEventsDto).ShouldBeTrue(republished.IsFailure ? republished.Error.Code : string.Empty);
        var events = store.Published.Skip(before).ToList();
        events.Where(announced => announced is not CourseContentIndexRequestedV1).Select(announced => announced.GetType()).ShouldBe(
        [
            typeof(CourseVersionPublishedV3),
            typeof(TestDefinitionPublishedV2),
            typeof(CourseThumbnailReleasedV1),
        ]);
        events.OfType<CourseVersionPublishedV3>().ShouldHaveSingleItem().Description.ShouldBe(version.Description.ShouldNotBeNull().Value);
        var lifetime = BlobUrlLifetime.From(BlobUrlLifetime.Maximum);
        var name = BlobName.From(thumbnail.Value);
        urls.ReadsBesideContent.ShouldBe([(name, lifetime, BlobReadHeaders.Attachment("image/png"))]);
        var expected = new CourseThumbnailReleasedV1(
            version.Id.Value,
            ThumbnailTypeV1.Png,
            urls.UrlFor(name, lifetime, "r").Url,
            Start.AddHours(1).AddMinutes(15));
        events.OfType<CourseThumbnailReleasedV1>().ShouldHaveSingleItem().ShouldBe(
            expected,
            "the URL first released expired fifteen minutes after the publish; the republish signs its own");
    }

    [Fact]
    public async Task The_answer_counts_the_thumbnail_releases_it_sent()
    {
        await PublishAsync(PublishCourseDetailsTests.InReviewWithDetails(".png", out _));
        await PublishAsync(PublishCourseDetailsTests.InReviewWithDetails(".webp", out _));
        var plain = DraftWithChapter(out var chapter);
        (plain.SetBlueprint(
            new TestBlueprint(QuestionCount.From(1), ScorePercent.From(80), RecurrenceInterval.Yearly),
            Author) is Unit).ShouldBeTrue();
        var question = plain.AddQuestion(QuestionId.New(), SingleChoice(chapter), AnswerOptionId.New).Value;
        (plain.ApproveQuestion(question, Author, AuthorsName, Now) is Unit).ShouldBeTrue();
        (plain.Describe(CourseDescription.From("Ohne Bild.")) is Unit).ShouldBeTrue();
        (plain.SubmitForReview(Author) is Unit).ShouldBeTrue();
        await PublishAsync(plain);
        var before = store.Published.Count;

        var republished = await RepublishAsync();

        (republished is EditorialRepublishedEventsDto).ShouldBeTrue(republished.IsFailure ? republished.Error.Code : string.Empty);
        republished.Value.CourseVersions.ShouldBe(3);
        republished.Value.FileReleases.ShouldBe(0);
        republished.Value.ThumbnailReleases.ShouldBe(2);
        store.Published.Skip(before).OfType<CourseVersionPublishedV3>().Count().ShouldBe(3);
        store.Published.Skip(before).OfType<CourseThumbnailReleasedV1>().Count().ShouldBe(2);
    }

    /// <summary>
    /// A version published before #503 has no description and no thumbnail: its row is loaded so, past today's rule, and
    /// the republish announces it as V3 with a null description and releases no thumbnail.
    /// </summary>
    [Fact]
    public async Task A_version_published_before_descriptions_is_announced_again_as_v3_without_one()
    {
        var version = DraftWithChapter(out var chapter);
        (version.SetBlueprint(
            new TestBlueprint(QuestionCount.From(1), ScorePercent.From(80), RecurrenceInterval.Yearly),
            Author) is Unit).ShouldBeTrue();
        var question = version.AddQuestion(QuestionId.New(), SingleChoice(chapter), AnswerOptionId.New).Value;
        (version.ApproveQuestion(question, Author, AuthorsName, Now) is Unit).ShouldBeTrue();
        (version.Describe(CourseDescription.From("Wird gleich wieder entfernt.")) is Unit).ShouldBeTrue();
        (version.SubmitForReview(Author) is Unit).ShouldBeTrue();
        await PublishAsync(version);
        // A row the rules would refuse, loaded by EF Core past them: a version published before #503 has no description.
        typeof(CourseVersion).GetProperty(nameof(CourseVersion.Description)).ShouldNotBeNull().SetValue(version, null);
        var before = store.Published.Count;

        var republished = await RepublishAsync();

        (republished is EditorialRepublishedEventsDto).ShouldBeTrue(republished.IsFailure ? republished.Error.Code : string.Empty);
        store.Published.Skip(before).OfType<CourseVersionPublishedV3>().ShouldHaveSingleItem().Description.ShouldBeNull();
        store.Published.Skip(before).OfType<CourseThumbnailReleasedV1>().ShouldBeEmpty();
        republished.Value.ThumbnailReleases.ShouldBe(0);
        urls.ReadsBesideContent.ShouldBeEmpty();
    }

    private Task<Result<EditorialRepublishedEventsDto, ApiError>> RepublishAsync() =>
        new RepublishCourseVersionsHandler(
            store,
            store,
            urls,
            writes,
            new InMemoryRepublishLock(),
            NullLogger<RepublishCourseVersionsHandler>.Instance)
            .HandleAsync(new RepublishCourseVersions(Author), TestContext.Current.CancellationToken);

    private async Task PublishAsync(CourseVersion version)
    {
        store.Stored.Add(version);
        var published = await new PublishCourseVersionHandler(
            store,
            store,
            publishUrls,
            writes,
            ReviewSettings.Default,
            time,
            NullLogger<PublishCourseVersionHandler>.Instance)
            .HandleAsync(new PublishCourseVersion(version.Id, Reviewer), TestContext.Current.CancellationToken);
        (published is Unit).ShouldBeTrue(published.IsFailure ? published.Error.Code : string.Empty);
    }
}

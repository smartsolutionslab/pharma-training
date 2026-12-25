using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.ReleaseCourseVersionContent;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using static SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions.CourseVersionBuilder;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;

/// <summary>
/// A consumer whose claim check expired before it copied the content asks for it again (#547, docs/adr/0054): Editorial
/// releases the version's content and its test definition once more, each written under its hash and with a read URL
/// signed now, as a new <see cref="CourseVersionPublishedV3"/> and a new <see cref="TestDefinitionPublishedV2"/> for that
/// version alone. A version it never published is logged and nothing is sent, since a retry cannot change that.
/// </summary>
public class ReleaseCourseVersionContentTests
{
    private static readonly DateTimeOffset Start = new(2027, 6, 7, 8, 45, 0, TimeSpan.Zero);

    private readonly InMemoryCourseVersionStore store = new();
    private readonly InMemoryBlobWrites writes = new();
    private readonly FakeLogger<ReleaseCourseVersionContentHandler> logger = new();
    private readonly FakeTimeProvider time;
    private readonly FakeBlobUrls urls;

    public ReleaseCourseVersionContentTests()
    {
        time = new FakeTimeProvider(Start);
        urls = new FakeBlobUrls(time);
    }

    [Fact]
    public async Task A_published_version_is_released_again_as_v3_and_test_definition_v2_with_urls_signed_now()
    {
        var version = Published();
        store.Stored.Add(version);
        time.Advance(TimeSpan.FromDays(3));

        await ShouldBeReleasedAgainAsync(version);
    }

    /// <summary>A consumer may hold back a version that was superseded since; it still needs its content.</summary>
    [Fact]
    public async Task A_superseded_version_is_released_again_too()
    {
        var version = Published();
        version.Supersede();
        version.Status.ShouldBe(CourseVersionStatus.Superseded);
        store.Stored.Add(version);
        time.Advance(TimeSpan.FromDays(3));

        await ShouldBeReleasedAgainAsync(version);
    }

    [Fact]
    public async Task A_retired_version_is_released_again_too()
    {
        var version = Published();
        version.Retire(Reviewer, Now).IsSuccess.ShouldBeTrue();
        store.Stored.Add(version);
        time.Advance(TimeSpan.FromDays(3));

        await ShouldBeReleasedAgainAsync(version);
    }

    [Fact]
    public async Task An_unknown_version_sends_nothing_and_is_logged_as_a_warning()
    {
        var unknown = CourseVersionId.New();

        var released = await Handler().HandleAsync(
            new ReleaseCourseVersionContent(unknown),
            TestContext.Current.CancellationToken);

        ShouldHaveSentNothing(released, unknown);
    }

    [Fact]
    public async Task A_version_never_published_sends_nothing_and_is_logged_as_a_warning()
    {
        var version = InReview();
        store.Stored.Add(version);

        var released = await Handler().HandleAsync(
            new ReleaseCourseVersionContent(version.Id),
            TestContext.Current.CancellationToken);

        ShouldHaveSentNothing(released, version.Id);
    }

    private async Task ShouldBeReleasedAgainAsync(CourseVersion version)
    {
        var lifetime = BlobUrlLifetime.From(BlobUrlLifetime.Maximum);

        var released = await Handler().HandleAsync(
            new ReleaseCourseVersionContent(version.Id),
            TestContext.Current.CancellationToken);

        released.IsSuccess.ShouldBeTrue(released.IsFailure ? released.Error.Code : string.Empty);
        writes.Writes.Count.ShouldBe(2, "the content and the test definition");
        var written = writes.ContentWrites.ShouldHaveSingleItem();
        var hash = ContentDocuments.Sha256Of(written.Content);
        written.Name.ShouldBe(BlobName.From($"course-versions/{version.Id.Value:D}/published/content-{hash}.json"));
        written.ContentType.ShouldBe("application/json");
        ContentDocuments.Deserialize<CourseVersionContentV1>(written.Content).CourseVersionId.ShouldBe(version.Id.Value);
        var test = writes.TestDefinitionWrites.ShouldHaveSingleItem();
        var testHash = ContentDocuments.Sha256Of(test.Content);
        test.Name.ShouldBe(BlobName.From($"course-versions/{version.Id.Value:D}/published/test-definition-{testHash}.json"));
        test.ContentType.ShouldBe("application/json");
        ContentDocuments.Deserialize<TestDefinitionContentV1>(test.Content).CourseVersionId.ShouldBe(version.Id.Value);
        urls.Reads.ShouldBe(
            [(written.Name, lifetime, BlobReadHeaders.Attachment("application/json")), (test.Name, lifetime, BlobReadHeaders.Attachment("application/json"))],
            ignoreOrder: true);
        store.Published.Select(announced => announced.GetType()).ShouldBe(
            [typeof(CourseVersionPublishedV3), typeof(TestDefinitionPublishedV2)],
            ignoreOrder: false);
        var announced = store.Published.OfType<CourseVersionPublishedV3>().ShouldHaveSingleItem();
        announced.CourseVersionId.ShouldBe(version.Id.Value);
        var expected = new ContentReleaseV1(
            hash,
            urls.UrlFor(written.Name, lifetime, "r").Url,
            Start.AddDays(3).AddMinutes(15));
        announced.Content.ShouldBe(expected);
        var questions = store.Published.OfType<TestDefinitionPublishedV2>().ShouldHaveSingleItem();
        questions.CourseVersionId.ShouldBe(version.Id.Value);
        questions.CourseId.ShouldBe(version.Course.Value);
        questions.MaxAttempts.ShouldBe(3);
        var expectedContentRelease = new ContentReleaseV1(
            testHash,
            urls.UrlFor(test.Name, lifetime, "r").Url,
            Start.AddDays(3).AddMinutes(15));
        questions.Questions.ShouldBe(expectedContentRelease);
        store.PublishedPerCommit.ShouldHaveSingleItem().Count.ShouldBe(2, "both in one commit");
        store.Commits.ShouldBe(1);
    }

    private void ShouldHaveSentNothing(
        Result<Unit, ApiError> released,
        CourseVersionId version)
    {
        released.IsSuccess.ShouldBeTrue("a retry cannot publish a version Editorial never published");
        writes.Writes.ShouldBeEmpty();
        urls.Reads.ShouldBeEmpty();
        store.Published.ShouldBeEmpty();
        var logged = logger.Collector.GetSnapshot().ShouldHaveSingleItem();
        logged.Level.ShouldBe(LogLevel.Warning);
        logged.Message.ShouldContain(version.Value.ToString("D"));
    }

    private ReleaseCourseVersionContentHandler Handler() => new(store, store, writes, urls, logger);
}

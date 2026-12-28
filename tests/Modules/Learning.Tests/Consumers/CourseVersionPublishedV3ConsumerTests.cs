using Microsoft.Extensions.Time.Testing;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Contracts.Learning;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.Consumers;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Tests.Consumers;

/// <summary>
/// #547: Learning takes a published version from <see cref="CourseVersionPublishedV3"/>, its chapter structure from the
/// <see cref="CourseVersionContentV1"/> document read through <see cref="IClaimCheckReads"/> into its own copy
/// (<c>course-versions/{version}/content-{sha256}.json</c>), stored once as it first arrived (ADR 0019, ADR 0054). A version
/// it already holds reads nothing; one whose claim check expired before Learning copied it is asked for again with
/// <see cref="LearningCourseVersionContentRequestedV1"/> and nothing stored; a document of another version, or one a
/// guard refuses, stores nothing.
/// </summary>
public class CourseVersionPublishedV3ConsumerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset Valid = Now.AddMinutes(15);

    private static readonly DateTimeOffset Expired = Now.AddDays(-3);

    private readonly FakeTimeProvider time = new(Now);

    private readonly InMemoryCourseVersionCopies copies = new();

    private readonly FakeClaimCheckReads claimChecks;

    public CourseVersionPublishedV3ConsumerTests() => claimChecks = new FakeClaimCheckReads(time);

    [Fact]
    public async Task A_published_version_is_stored_with_its_course_number_and_the_chapter_structure_of_its_document_once_the_unit_of_work_commits()
    {
        var courseId = Guid.CreateVersion7();
        var courseVersionId = Guid.CreateVersion7();
        var text = CourseVersionEvents.Text(1);
        var pdf = CourseVersionEvents.Pdf(2);
        var video = CourseVersionEvents.Video(3, 420);

        await Consumer().HandleAsync(
            Publish(courseId, courseVersionId, 3, [video, text, pdf]),
            TestContext.Current.CancellationToken);

        var copy = copies.Versions.ShouldHaveSingleItem();
        copy.Id.Value.ShouldBe(courseVersionId);
        copy.CourseId.Value.ShouldBe(courseId);
        copy.VersionNumber.Value.ShouldBe(3);
        copy.Chapters
            .OrderBy(chapter => chapter.Position.Value)
            .Select(chapter => (
                chapter.CourseVersionId.Value,
                chapter.ChapterId.Value,
                chapter.Position.Value,
                chapter.Kind,
                chapter.VideoDurationSeconds?.Value))
            .ShouldBe(
            [
                (courseVersionId, text.ChapterId, 1, ChapterKind.Text, (int?)null),
                (courseVersionId, pdf.ChapterId, 2, ChapterKind.Pdf, (int?)null),
                (courseVersionId, video.ChapterId, 3, ChapterKind.Video, (int?)420),
            ]);
        copies.Commits.ShouldBe(1);
        copies.Published.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_document_is_read_from_the_released_url_into_a_copy_named_after_the_version_and_its_hash()
    {
        var courseVersionId = Guid.CreateVersion7();
        var published = Publish(Guid.CreateVersion7(), courseVersionId, 1, [CourseVersionEvents.Text(1)]);

        await Consumer().HandleAsync(published, TestContext.Current.CancellationToken);

        var (source, sha256, copy) = claimChecks.Reads.ShouldHaveSingleItem();
        source.ShouldBe(new BlobUrl(published.Content.ReadUrl, published.Content.ExpiresAt));
        sha256.ShouldBe(published.Content.Sha256);
        copy.ShouldBe(BlobName.From($"course-versions/{courseVersionId:D}/content-{published.Content.Sha256}.json"));
    }

    [Fact]
    public async Task A_version_whose_copy_learning_already_holds_is_stored_from_that_copy_although_its_url_has_expired()
    {
        var courseVersionId = Guid.CreateVersion7();
        var text = CourseVersionEvents.Text(1);
        var document = ContentDocuments.Serialize(new CourseVersionContentV1(courseVersionId, [text]));
        var content = CourseVersionEvents.Release(document, Expired);
        claimChecks.Copies[BlobName.From($"course-versions/{courseVersionId:D}/content-{content.Sha256}.json")] = document;

        await Consumer().HandleAsync(
            CourseVersionEvents.PublishedV3(Guid.CreateVersion7(), courseVersionId, 1, content),
            TestContext.Current.CancellationToken);

        copies.Versions.ShouldHaveSingleItem().Chapters.ShouldHaveSingleItem().ChapterId.Value.ShouldBe(text.ChapterId);
        copies.Published.ShouldBeEmpty();
        claimChecks.CopiesMade.ShouldBe(0);
    }

    [Fact]
    public async Task A_version_released_again_with_a_new_url_is_read_through_the_same_copy()
    {
        var courseVersionId = Guid.CreateVersion7();
        IReadOnlyList<CourseChapterV1> chapters = [CourseVersionEvents.Text(1), CourseVersionEvents.Video(2, 60)];
        var first = Publish(Guid.CreateVersion7(), courseVersionId, 1, chapters);
        var again = Publish(first.CourseId, courseVersionId, 1, chapters);

        // The first attempt copies the document, then fails to commit; the redelivery is a release with a fresh URL.
        await new CourseVersionPublishedV3Consumer(
            new InMemoryCourseVersionCopies(),
            new FailingLearningUnitOfWork(),
            claimChecks)
            .HandleAsync(first, TestContext.Current.CancellationToken)
            .ShouldThrowAsync<InvalidOperationException>();
        await Consumer().HandleAsync(again, TestContext.Current.CancellationToken);

        again.Content.ReadUrl.ShouldNotBe(first.Content.ReadUrl);
        claimChecks.Reads.Select(read => read.Copy).Distinct().ShouldHaveSingleItem();
        claimChecks.CopiesMade.ShouldBe(1);
        copies.Versions.ShouldHaveSingleItem().Id.Value.ShouldBe(courseVersionId);
    }

    [Fact]
    public async Task A_version_whose_url_expired_before_learning_copied_it_is_requested_again_and_nothing_stored()
    {
        var courseVersionId = Guid.CreateVersion7();
        var document = ContentDocuments.Serialize(new CourseVersionContentV1(
            courseVersionId,
            [CourseVersionEvents.Text(1)]));
        var published = CourseVersionEvents.PublishedV3(
            Guid.CreateVersion7(),
            courseVersionId,
            1,
            CourseVersionEvents.Release(document, Expired));

        await Consumer().HandleAsync(published, TestContext.Current.CancellationToken);

        copies.Versions.ShouldBeEmpty();
        copies.Published.ShouldHaveSingleItem().ShouldBeOfType<LearningCourseVersionContentRequestedV1>().CourseVersionId.ShouldBe(courseVersionId);
        copies.Commits.ShouldBe(1);
    }

    [Fact]
    public async Task A_version_delivered_twice_is_stored_once_as_it_first_arrived_and_its_content_is_not_read_again()
    {
        var consumer = Consumer();
        var first = Publish(Guid.CreateVersion7(), Guid.CreateVersion7(), 1, [CourseVersionEvents.Text(1)]);
        await consumer.HandleAsync(first, TestContext.Current.CancellationToken);
        var firstChapter = copies.Versions.ShouldHaveSingleItem().Chapters.ShouldHaveSingleItem().ChapterId;
        claimChecks.Reads.Clear();

        await consumer.HandleAsync(
            Publish(
                first.CourseId,
                first.CourseVersionId,
                1,
                [CourseVersionEvents.Pdf(1), CourseVersionEvents.Video(2, 60)]),
            TestContext.Current.CancellationToken);
        await consumer.HandleAsync(
            CourseVersionEvents.PublishedV3(
                first.CourseId,
                first.CourseVersionId,
                1,
                CourseVersionEvents.Release([], Expired)),
            TestContext.Current.CancellationToken);

        copies.Versions.ShouldHaveSingleItem().Chapters.ShouldHaveSingleItem().ChapterId.ShouldBe(firstChapter);
        copies.Commits.ShouldBe(1);
        copies.Published.ShouldBeEmpty();
        claimChecks.Reads.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_document_of_another_version_is_refused_and_nothing_stored()
    {
        var document = ContentDocuments.Serialize(new CourseVersionContentV1(
            Guid.CreateVersion7(),
            [CourseVersionEvents.Text(1)]));
        var content = CourseVersionEvents.Release(document, Valid);
        claimChecks.Serve(content.ReadUrl, document);

        var refused = await Should.ThrowAsync<GuardException>(() =>
            Consumer().HandleAsync(
                CourseVersionEvents.PublishedV3(Guid.CreateVersion7(), Guid.CreateVersion7(), 1, content),
                TestContext.Current.CancellationToken));

        refused.ParamName.ShouldBe(nameof(CourseVersionContentV1.CourseVersionId));
        copies.Versions.ShouldBeEmpty();
        copies.Commits.ShouldBe(0);
    }

    [Fact]
    public async Task A_version_without_a_claim_check_is_refused_by_its_name_and_nothing_read()
    {
        var published = Publish(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            1,
            [CourseVersionEvents.Text(1)]) with
        { Content = null! };

        var refused = await Should.ThrowAsync<GuardException>(() => Consumer().HandleAsync(
            published,
            TestContext.Current.CancellationToken));

        refused.ParamName.ShouldBe(nameof(CourseVersionPublishedV3.Content));
        claimChecks.Reads.ShouldBeEmpty();
        copies.Versions.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("empty course id", nameof(CourseVersionPublishedV3.CourseId))]
    [InlineData("empty course version id", nameof(CourseVersionPublishedV3.CourseVersionId))]
    [InlineData("version number 0", nameof(CourseVersionPublishedV3.VersionNumber))]
    [InlineData("null chapters", nameof(CourseVersionContentV1.Chapters))]
    [InlineData("no chapters", nameof(CourseVersionContentV1.Chapters))]
    [InlineData("an empty chapter id", nameof(CourseChapterV1.ChapterId))]
    [InlineData("a duplicate chapter id", nameof(CourseChapterV1.ChapterId))]
    [InlineData("position 0", nameof(CourseChapterV1.Position))]
    [InlineData("a video without a duration", nameof(CourseChapterV1.VideoDurationSeconds))]
    [InlineData("a video of 0 seconds", nameof(CourseChapterV1.VideoDurationSeconds))]
    [InlineData("a video longer than 4 hours", nameof(CourseChapterV1.VideoDurationSeconds))]
    public async Task A_malformed_version_is_refused_by_name(
        string malformation,
        string field)
    {
        var refused = await Should.ThrowAsync<GuardException>(() =>
            Consumer().HandleAsync(Malformed(malformation), TestContext.Current.CancellationToken));

        refused.ParamName.ShouldBe(field);
        copies.Versions.ShouldBeEmpty();
        copies.Commits.ShouldBe(0);
    }

    /// <summary>
    /// A regression pin: only a video chapter must carry its duration (#43). A text or PDF chapter with a stray one is
    /// still accepted, as the tolerant reader ignores what it does not need, and stored without it.
    /// </summary>
    [Fact]
    public async Task A_text_or_pdf_chapter_with_a_duration_is_stored_without_one_being_asked_for()
    {
        var text = CourseVersionEvents.Text(1) with { VideoDurationSeconds = 30 };
        var pdf = CourseVersionEvents.Pdf(2) with { VideoDurationSeconds = 0 };

        await Consumer().HandleAsync(
            Publish(Guid.CreateVersion7(), Guid.CreateVersion7(), 1, [text, pdf]),
            TestContext.Current.CancellationToken);

        copies.Versions.ShouldHaveSingleItem().Chapters.Select(chapter => chapter.ChapterId.Value).ShouldBe(
            [text.ChapterId, pdf.ChapterId],
            ignoreOrder: true);
        copies.Versions.ShouldHaveSingleItem().Chapters.ShouldAllBe(chapter => chapter.VideoDurationSeconds == null);
        copies.Commits.ShouldBe(1);
    }

    private CourseVersionPublishedV3Consumer Consumer() => new(copies, copies, claimChecks);

    /// <summary>Editorial's release of the version: its document served behind a URL valid for 15 minutes, and V3 naming it.</summary>
    private CourseVersionPublishedV3 Publish(
        Guid courseId,
        Guid courseVersionId,
        int versionNumber,
        IReadOnlyList<CourseChapterV1> chapters)
    {
        var document = ContentDocuments.Serialize(new CourseVersionContentV1(courseVersionId, chapters));
        var content = CourseVersionEvents.Release(document, Valid);
        claimChecks.Serve(content.ReadUrl, document);
        return CourseVersionEvents.PublishedV3(courseId, courseVersionId, versionNumber, content);
    }

    private CourseVersionPublishedV3 Malformed(string malformation)
    {
        var courseId = Guid.CreateVersion7();
        var courseVersionId = Guid.CreateVersion7();
        var text = CourseVersionEvents.Text(1);
        var video = CourseVersionEvents.Video(2, 60);
        return malformation switch
        {
            "empty course id" => Publish(Guid.Empty, courseVersionId, 1, [text, video]),
            "empty course version id" => Publish(courseId, Guid.Empty, 1, [text, video]),
            "version number 0" => Publish(courseId, courseVersionId, 0, [text, video]),
            "null chapters" => Publish(courseId, courseVersionId, 1, null!),
            "no chapters" => Publish(courseId, courseVersionId, 1, []),
            "an empty chapter id" => Publish(courseId, courseVersionId, 1, [text with { ChapterId = Guid.Empty }]),
            "a duplicate chapter id" => Publish(
                courseId,
                courseVersionId,
                1,
                [text, CourseVersionEvents.Pdf(2) with { ChapterId = text.ChapterId }]),
            "position 0" => Publish(courseId, courseVersionId, 1, [text with { Position = 0 }]),
            "a video without a duration" => Publish(
                courseId,
                courseVersionId,
                1,
                [text, video with { VideoDurationSeconds = null }]),
            "a video of 0 seconds" => Publish(
                courseId,
                courseVersionId,
                1,
                [text, video with { VideoDurationSeconds = 0 }]),
            "a video longer than 4 hours" => Publish(
                courseId,
                courseVersionId,
                1,
                [text, video with { VideoDurationSeconds = 14_401 }]),
            _ => throw new InvalidOperationException($"{malformation} is no malformation this test knows."),
        };
    }
}

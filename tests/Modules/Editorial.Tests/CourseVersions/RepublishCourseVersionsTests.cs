using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Contracts;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.DraftNextVersion;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.PublishCourseVersion;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.RepublishCourseVersions;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.RetireCourseVersion;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using static SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions.CourseVersionBuilder;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;

/// <summary>
/// An editor republishes what Editorial announced about its course versions (#189), for a subscriber that bound its
/// queue after the events went out: every version that was published gets its <see cref="CourseVersionPublishedV3"/>
/// and its <see cref="TestDefinitionPublishedV2"/> again (never V1, V2 or test definition V1 since #553), and every
/// version that was retired its <see cref="CourseVersionRetiredV1"/>, by course and version number, one commit per version. A published version with
/// PDF or video chapters gets its <see cref="ChapterFilesReleasedV1"/> too, with read URLs signed when it runs (#264),
/// since the ones first released expired fifteen minutes after the publish. The versions reach
/// their states through the module's own handlers on the same store, so the events first announced are in
/// <see cref="InMemoryCourseVersionStore.Published"/> before the republish runs.
/// </summary>
public class RepublishCourseVersionsTests
{
    private static readonly DateTimeOffset Start = new(2027, 5, 3, 7, 30, 0, TimeSpan.Zero);

    // The in-memory unit of work fills no metadata, and reading it throws: the payload is compared without it.
    private static readonly JsonSerializerOptions WithoutMetadata = new()
    {
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { DropMetadata } },
    };

    private readonly InMemoryCourseVersionStore store = new();
    private readonly FakeTimeProvider time = new(Start);
    private readonly FakeBlobUrls publishUrls;
    private readonly FakeBlobUrls urls;
    private readonly InMemoryBlobWrites writes = new();

    public RepublishCourseVersionsTests()
    {
        publishUrls = new FakeBlobUrls(time);
        urls = new FakeBlobUrls(time);
    }

    [Fact]
    public async Task Every_published_version_is_announced_again_with_its_test_definition()
    {
        var hygiene = await PublishedAsync("Hygiene 2027");
        var storage = await PublishedAsync("Lagerung 2027");
        var before = store.Published.Count;

        var republished = await RepublishAsync();

        (republished is EditorialRepublishedEventsDto).ShouldBeTrue();
        var events = store.Published.Skip(before).ToList();
        events.OfType<CourseVersionPublishedV3>().Select(announced => announced.CourseVersionId).ShouldBe(
            [hygiene.Id.Value, storage.Id.Value],
            ignoreOrder: true);
        events.OfType<TestDefinitionPublishedV2>().Select(announced => announced.CourseVersionId).ShouldBe(
            [hygiene.Id.Value, storage.Id.Value],
            ignoreOrder: true);
        events.OfType<CourseVersionRetiredV1>().ShouldBeEmpty();
        events.Count(announced => announced is not CourseContentIndexRequestedV1).ShouldBe(
            4,
            "V3 and test definition V2 (#547) of each, and nothing unbounded (#553)");
    }

    [Fact]
    public async Task A_superseded_version_is_announced_again_too()
    {
        var first = await PublishedAsync("Hygiene 2027");
        var next = await PublishedNextAsync(first);
        first.Status.ShouldBe(CourseVersionStatus.Superseded);
        var before = store.Published.Count;

        await RepublishAsync();

        var events = store.Published.Skip(before).ToList();
        events.OfType<CourseVersionPublishedV3>().Select(announced => announced.CourseVersionId).ShouldBe(
            [first.Id.Value, next.Id.Value],
            ignoreOrder: true);
        events.OfType<TestDefinitionPublishedV2>().Select(announced => announced.CourseVersionId).ShouldBe(
            [first.Id.Value, next.Id.Value],
            ignoreOrder: true);
    }

    [Fact]
    public async Task A_retired_version_is_announced_as_published_then_as_retired()
    {
        var version = await PublishedAsync("Hygiene 2027");
        await RetiredAsync(version);
        var before = store.Published.Count;

        await RepublishAsync();

        var events = store.Published.Skip(before).ToList();
        events.Where(announced => announced is not CourseContentIndexRequestedV1).Select(Describe).ShouldBe(
        [
            (nameof(CourseVersionPublishedV3), version.Id.Value),
            (nameof(TestDefinitionPublishedV2), version.Id.Value),
            (nameof(CourseVersionRetiredV1), version.Id.Value),
        ]);
    }

    /// <summary>Only what was announced goes out again: a draft and a version in review were never published.</summary>
    [Fact]
    public async Task Drafts_and_versions_in_review_are_not_announced()
    {
        store.Stored.Add(Draft("Entwurf 2027"));
        store.Stored.Add(InReview("In Prüfung 2027"));
        var published = await PublishedAsync("Hygiene 2027");
        var before = store.Published.Count;

        await RepublishAsync();

        store.Published.Skip(before).Where(announced => announced is not CourseContentIndexRequestedV1).Select(announced => Describe(announced).Version).Distinct().ShouldBe([published.Id.Value]);
    }

    /// <summary>
    /// The versions are kept in the store in the reverse of the expected order, so the order comes from the handler and
    /// not from where they happen to be stored.
    /// </summary>
    [Fact]
    public async Task Versions_go_out_in_course_and_version_order_each_published_then_its_test_definition_then_its_retirement()
    {
        var first = await PublishedAsync("Hygiene 2027");
        var next = await PublishedNextAsync(first);
        await RetiredAsync(first);
        var other = await PublishedAsync("Lagerung 2027");
        var retired = await PublishedAsync("Betäubungsmittel 2027");
        await RetiredAsync(retired);
        store.Stored.Sort((left, right) => CompareByCourseAndNumber(right, left));
        List<CourseVersion> expectedOrder = [.. new[] { first, next, other, retired }.Order(Comparer<CourseVersion>.Create(CompareByCourseAndNumber))];
        List<(string Type, Guid Version)> expected = [];
        foreach (var version in expectedOrder)
        {
            expected.Add((nameof(CourseVersionPublishedV3), version.Id.Value));
            expected.Add((nameof(TestDefinitionPublishedV2), version.Id.Value));
            if (version.Status == CourseVersionStatus.Retired)
            {
                expected.Add((nameof(CourseVersionRetiredV1), version.Id.Value));
            }
        }

        var before = store.Published.Count;

        await RepublishAsync();

        store.Published.Skip(before).Where(announced => announced is not CourseContentIndexRequestedV1).Select(Describe).ShouldBe(expected);
    }

    /// <summary>
    /// Every version reached its state through a handler, so every event first announced is in the store: each event the
    /// republish sends has an original of the same type and version, equal field for field but for the metadata.
    /// </summary>
    [Fact]
    public async Task Each_republished_event_carries_what_its_publish_or_retirement_announced()
    {
        var first = await PublishedAsync("Hygiene 2027");
        await PublishedNextAsync(first);
        await RetiredAsync(first);
        await PublishedAsync("Lagerung 2027");
        List<IntegrationEvent> sent = [.. store.Published];
        List<IntegrationEvent> originals = [.. sent.Where(announced => announced is not CourseContentIndexRequestedV1)];

        await RepublishAsync();

        var republished = store.Published.Skip(sent.Count).Where(announced => announced is not CourseContentIndexRequestedV1).ToList();
        republished.Count.ShouldBe(originals.Count);
        foreach (var announced in republished)
        {
            var original = originals.Where(candidate => Describe(candidate) == Describe(announced)).ShouldHaveSingleItem(Describe(announced).ToString());
            Payload(announced).ShouldBe(Payload(original));
        }
    }

    /// <summary>One commit per announced version, holding that version's events and no other's.</summary>
    [Fact]
    public async Task Each_version_is_committed_on_its_own()
    {
        var first = await PublishedAsync("Hygiene 2027");
        await PublishedNextAsync(first);
        await RetiredAsync(first);
        await PublishedAsync("Lagerung 2027");
        store.Stored.Add(Draft("Entwurf 2027"));
        var commitsBefore = store.Commits;

        await RepublishAsync();

        (store.Commits - commitsBefore).ShouldBe(3);
        var commits = store.PublishedPerCommit.Skip(commitsBefore).ToList();
        commits.Count.ShouldBe(3);
        commits.ShouldAllBe(events => events.Count > 0);
        foreach (var events in commits)
        {
            events.Where(announced => announced is not CourseContentIndexRequestedV1).Select(announced => Describe(announced).Version).Distinct().ShouldHaveSingleItem();
        }
    }

    /// <summary>
    /// #616: a republish run requests each course's index once, in the commit of the course's last version in the run,
    /// so every published course is indexed again; a draft's course, never announced, is not.
    /// </summary>
    [Fact]
    public async Task A_republish_run_requests_the_course_content_index_once_per_course()
    {
        var first = await PublishedAsync("Hygiene 2027");
        var next = await PublishedNextAsync(first);
        await RetiredAsync(first);
        var storage = await PublishedAsync("Lagerung 2027");
        var draft = Draft("Entwurf 2027");
        store.Stored.Add(draft);
        var commitsBefore = store.Commits;

        await RepublishAsync();

        var commits = store.PublishedPerCommit.Skip(commitsBefore).ToList();
        var requests = commits.SelectMany(events => events.OfType<CourseContentIndexRequestedV1>()).ToList();
        requests.Select(requested => requested.CourseId).ShouldBe(
            [first.Course.Value, storage.Course.Value],
            ignoreOrder: true);
        foreach (var last in new[] { next, storage })
        {
            var commit = commits.Single(events =>
                events.OfType<CourseVersionPublishedV3>().Any(announced => announced.CourseVersionId == last.Id.Value));
            commit.OfType<CourseContentIndexRequestedV1>().ShouldHaveSingleItem().CourseId.ShouldBe(last.Course.Value);
        }
    }

    [Fact]
    public async Task The_answer_counts_the_versions_test_definitions_and_retirements_announced()
    {
        var first = await PublishedAsync("Hygiene 2027");
        await PublishedNextAsync(first);
        await RetiredAsync(first);
        await PublishedAsync("Lagerung 2027");
        store.Stored.Add(InReview("In Prüfung 2027"));

        var republished = await RepublishAsync();

        (republished is EditorialRepublishedEventsDto).ShouldBeTrue();
        republished.ShouldSucceed().CourseVersions.ShouldBe(3);
        republished.ShouldSucceed().TestDefinitions.ShouldBe(3);
        republished.ShouldSucceed().Retirements.ShouldBe(1);
    }

    /// <summary>
    /// #264: the first release's URLs lived fifteen minutes after the publish, so the republish signs new ones, the way
    /// the publish signs them: on each PDF and video chapter's file, for the longest a URL lives, inline with the kind's
    /// type, expiring fifteen minutes after the republish.
    /// </summary>
    [Fact]
    public async Task A_version_with_files_has_them_released_again_with_read_urls_signed_when_it_is_republished()
    {
        var version = InReviewWithFiles(out var pdf, out var video);
        store.Stored.Add(version);
        await PublishAsync(version);
        var original = store.Published.OfType<ChapterFilesReleasedV1>().ShouldHaveSingleItem();
        time.Advance(TimeSpan.FromHours(2));
        var before = store.Published.Count;
        var pdfFile = BlobName.From(PdfFile(version));
        var videoFile = BlobName.From(VideoFile(version));
        var lifetime = BlobUrlLifetime.From(BlobUrlLifetime.Maximum);

        await RepublishAsync();

        urls.ReadsBesideContent.ShouldBe(
        [
            (pdfFile, lifetime, BlobReadHeaders.Inline("application/pdf")),
            (videoFile, lifetime, BlobReadHeaders.Inline("video/mp4")),
        ]);
        urls.Uploads.ShouldBeEmpty();
        var released = store.Published.Skip(before).OfType<ChapterFilesReleasedV1>().ShouldHaveSingleItem();
        released.CourseVersionId.ShouldBe(version.Id.Value);
        IReadOnlyList<ReleasedChapterFileV1> expected =
        [
            new ReleasedChapterFileV1(
                pdf.Value,
                ChapterKindV1.Pdf,
                urls.UrlFor(pdfFile, lifetime, "r").Url,
                Start.AddHours(2).AddMinutes(15)),
            new ReleasedChapterFileV1(
                video.Value,
                ChapterKindV1.Video,
                urls.UrlFor(videoFile, lifetime, "r").Url,
                Start.AddHours(2).AddMinutes(15)),
        ];
        released.Files.ShouldBe(expected);
        original.Files.Select(file => file.ExpiresAt).ShouldAllBe(expiresAt => expiresAt == Start.AddMinutes(15));
    }

    /// <summary>
    /// #554: the republish releases a version's files the way the publish does, at most twenty per release, in chapter
    /// order, in the version's one commit; the run still counts one file release per version.
    /// </summary>
    [Fact]
    public async Task A_version_with_more_files_than_one_release_holds_has_them_released_again_across_several_in_one_commit()
    {
        var version = InReviewWithPdfs(41, out var pdfs);
        store.Stored.Add(version);
        await PublishAsync(version);
        var before = store.Published.Count;
        var commitsBefore = store.Commits;

        var republished = await RepublishAsync();

        (republished is EditorialRepublishedEventsDto).ShouldBeTrue();
        republished.ShouldSucceed().FileReleases.ShouldBe(1);
        var releases = store.Published.Skip(before).OfType<ChapterFilesReleasedV1>().ToList();
        releases.Select(release => release.Files.Count).ShouldBe([20, 20, 1]);
        releases.ShouldAllBe(release => release.CourseVersionId == version.Id.Value);
        releases.SelectMany(release => release.Files).Select(file => file.ChapterId).ShouldBe(pdfs.Select(pdf => pdf.Value));
        (store.Commits - commitsBefore).ShouldBe(1);
    }

    /// <summary>The files go out as they first did, in the version's commit after its test definition, and before its retirement.</summary>
    [Fact]
    public async Task A_retired_version_with_files_is_announced_published_test_definition_files_then_retired_in_one_commit()
    {
        var version = InReviewWithFiles(out _, out _);
        store.Stored.Add(version);
        await PublishAsync(version);
        await RetiredAsync(version);
        var before = store.Published.Count;
        var commitsBefore = store.Commits;

        await RepublishAsync();

        store.Published.Skip(before).Where(announced => announced is not CourseContentIndexRequestedV1).Select(Describe).ShouldBe(
        [
            (nameof(CourseVersionPublishedV3), version.Id.Value),
            (nameof(TestDefinitionPublishedV2), version.Id.Value),
            (nameof(ChapterFilesReleasedV1), version.Id.Value),
            (nameof(CourseVersionRetiredV1), version.Id.Value),
        ]);
        (store.Commits - commitsBefore).ShouldBe(1);
    }

    /// <summary>
    /// #547: the republish releases each published version's content again, the way the publish did: the same document
    /// under the same hash name, which the create-only write finds already there, with a read URL signed when it runs.
    /// </summary>
    [Fact]
    public async Task A_published_version_has_its_content_released_again_under_the_same_hash_with_a_url_signed_when_it_is_republished()
    {
        var version = await PublishedAsync("Hygiene 2027");
        var original = store.Published.OfType<CourseVersionPublishedV3>().ShouldHaveSingleItem();
        time.Advance(TimeSpan.FromHours(2));
        var before = store.Published.Count;
        var lifetime = BlobUrlLifetime.From(BlobUrlLifetime.Maximum);

        var republished = await RepublishAsync();

        republished.ShouldSucceed();
        var contentWrites = writes.ContentWrites;
        contentWrites.Count.ShouldBe(2, "one write at the publish, one at the republish");
        contentWrites[0].Name.ShouldBe(contentWrites[1].Name);
        contentWrites[1].Outcome.ShouldBe(BlobWriteOutcome.AlreadyThere);
        var name = contentWrites[1].Name;
        name.Value.ShouldBe($"course-versions/{version.Id.Value:D}/published/content-{original.Content.Sha256}.json");
        urls.ContentReads.ShouldBe([(name, lifetime, BlobReadHeaders.Attachment("application/json"))]);
        var released = store.Published.Skip(before).OfType<CourseVersionPublishedV3>().ShouldHaveSingleItem();
        released.CourseVersionId.ShouldBe(version.Id.Value);
        var expected = new ContentReleaseV1(
            original.Content.Sha256,
            urls.UrlFor(name, lifetime, "r").Url,
            Start.AddHours(2).AddMinutes(15));
        released.Content.ShouldBe(expected);
        original.Content.ExpiresAt.ShouldBe(Start.AddMinutes(15));
    }

    /// <summary>
    /// #547: the republish releases each published version's test definition again, the way the publish did: the same
    /// document under the same hash name, which the create-only write finds already there, with a read URL signed when it
    /// runs, as test definition V2 right after V3.
    /// </summary>
    [Fact]
    public async Task A_published_version_has_its_test_definition_released_again_under_the_same_hash_with_a_url_signed_when_it_is_republished()
    {
        var version = await PublishedAsync("Hygiene 2027");
        var original = store.Published.OfType<TestDefinitionPublishedV2>().ShouldHaveSingleItem();
        time.Advance(TimeSpan.FromHours(2));
        var before = store.Published.Count;
        var lifetime = BlobUrlLifetime.From(BlobUrlLifetime.Maximum);

        var republished = await RepublishAsync();

        republished.ShouldSucceed();
        var testWrites = writes.TestDefinitionWrites;
        testWrites.Count.ShouldBe(2, "one write at the publish, one at the republish");
        testWrites[0].Name.ShouldBe(testWrites[1].Name);
        testWrites[1].Outcome.ShouldBe(BlobWriteOutcome.AlreadyThere);
        var name = testWrites[1].Name;
        name.Value.ShouldBe($"course-versions/{version.Id.Value:D}/published/test-definition-{original.Questions.Sha256}.json");
        urls.TestDefinitionReads.ShouldBe([(name, lifetime, BlobReadHeaders.Attachment("application/json"))]);
        var released = store.Published.Skip(before).OfType<TestDefinitionPublishedV2>().ShouldHaveSingleItem();
        released.CourseVersionId.ShouldBe(version.Id.Value);
        var expected = new ContentReleaseV1(
            original.Questions.Sha256,
            urls.UrlFor(name, lifetime, "r").Url,
            Start.AddHours(2).AddMinutes(15));
        released.Questions.ShouldBe(expected);
        original.Questions.ExpiresAt.ShouldBe(Start.AddMinutes(15));
    }

    /// <summary>A text-only version released no files when it was published, so its republish signs and releases none either.</summary>
    [Fact]
    public async Task A_text_only_version_signs_nothing_and_releases_no_files()
    {
        await PublishedAsync("Hygiene 2027");
        var before = store.Published.Count;

        var republished = await RepublishAsync();

        urls.ReadsBesideContent.ShouldBeEmpty();
        store.Published.Skip(before).OfType<ChapterFilesReleasedV1>().ShouldBeEmpty();
        republished.ShouldSucceed().FileReleases.ShouldBe(0);
    }

    [Fact]
    public async Task The_answer_counts_the_file_releases_sent_one_per_version_with_files()
    {
        var withFiles = InReviewWithFiles(out _, out _);
        store.Stored.Add(withFiles);
        await PublishAsync(withFiles);
        await PublishedAsync("Lagerung 2027");

        var republished = await RepublishAsync();

        (republished is EditorialRepublishedEventsDto).ShouldBeTrue();
        republished.ShouldSucceed().CourseVersions.ShouldBe(2);
        republished.ShouldSucceed().TestDefinitions.ShouldBe(2);
        republished.ShouldSucceed().FileReleases.ShouldBe(1);
        republished.ShouldSucceed().Retirements.ShouldBe(0);
    }

    [Fact]
    public async Task With_nothing_ever_published_nothing_is_announced_or_committed_and_every_count_is_zero()
    {
        store.Stored.Add(Draft("Entwurf 2027"));
        store.Stored.Add(InReview("In Prüfung 2027"));

        var republished = await RepublishAsync();

        (republished is EditorialRepublishedEventsDto).ShouldBeTrue();
        republished.ShouldSucceed().CourseVersions.ShouldBe(0);
        republished.ShouldSucceed().TestDefinitions.ShouldBe(0);
        republished.ShouldSucceed().FileReleases.ShouldBe(0);
        republished.ShouldSucceed().Retirements.ShouldBe(0);
        urls.Reads.ShouldBeEmpty();
        store.Published.ShouldBeEmpty();
        store.Commits.ShouldBe(0);
    }

    /// <summary>
    /// #553: V1, V2 and test definition V1 carry a version's chapters and questions in the message, so a large version
    /// exceeds what Service Bus Standard accepts; nothing consumes them since #547, and a republish sends none of them.
    /// </summary>
    [Fact]
    public async Task A_republish_sends_no_course_version_v1_or_v2_and_no_test_definition_v1()
    {
        var first = await PublishedAsync("Hygiene 2027");
        await PublishedNextAsync(first);
        await RetiredAsync(first);
        var before = store.Published.Count;

        await RepublishAsync();

        var types = store.Published.Skip(before).Select(announced => announced.GetType()).ToList();
        types.ShouldNotContain(typeof(CourseVersionPublishedV1));
        types.ShouldNotContain(typeof(CourseVersionPublishedV2));
        types.ShouldNotContain(typeof(TestDefinitionPublishedV1));
    }

    private static int CompareByCourseAndNumber(
        CourseVersion left,
        CourseVersion right)
    {
        var byCourse = left.Course.Value.CompareTo(right.Course.Value);
        if (byCourse != 0) return byCourse;

        return left.Number.Value.CompareTo(right.Number.Value);
    }

    private static (string Type, Guid Version) Describe(IntegrationEvent announced) =>
        announced switch
        {
            CourseVersionPublishedV3 published => (nameof(CourseVersionPublishedV3), published.CourseVersionId),
            CourseThumbnailReleasedV1 released => (nameof(CourseThumbnailReleasedV1), released.CourseVersionId),
            TestDefinitionPublishedV2 test => (nameof(TestDefinitionPublishedV2), test.CourseVersionId),
            CourseVersionRetiredV1 retired => (nameof(CourseVersionRetiredV1), retired.CourseVersionId),
            ChapterFilesReleasedV1 released => (nameof(ChapterFilesReleasedV1), released.CourseVersionId),
            _ => throw new InvalidOperationException($"Editorial announced an unexpected {announced.GetType().Name}."),
        };

    private static string Payload(IntegrationEvent announced) => JsonSerializer.Serialize(
        announced,
        announced.GetType(),
        WithoutMetadata);

    private static void DropMetadata(JsonTypeInfo type)
    {
        if (type.Kind != JsonTypeInfoKind.Object) return;

        for (var index = type.Properties.Count - 1; index >= 0; index--)
        {
            if (type.Properties[index].Name == nameof(IntegrationEvent.Metadata))
            {
                type.Properties.RemoveAt(index);
            }
        }
    }

    private static string PdfFile(CourseVersion version) => $"course-versions/{version.Id.Value:D}/0193a1b2-0000-7000-8000-000000000001.pdf";

    private static string VideoFile(CourseVersion version) => $"course-versions/{version.Id.Value:D}/0193a1b2-0000-7000-8000-000000000002.mp4";

    /// <summary>A version with a text, a PDF and a video chapter, in that order, and one approved question, submitted by the author.</summary>
    private static CourseVersion InReviewWithFiles(
        out ChapterIdentifier pdf,
        out ChapterIdentifier video)
    {
        var version = DraftWithChapter(out var text);
        pdf = ChapterIdentifier.New();
        video = ChapterIdentifier.New();
        (version.AddChapter(Chapter.OfPdf(
            pdf,
            ChapterTitle.From("Merkblatt"),
            BlobReference.From(PdfFile(version)),
            PdfTextExtraction.NoText,
            null)) is ChapterIdentifier).ShouldBeTrue();
        (version.AddChapter(Chapter.OfVideo(
            video,
            ChapterTitle.From("Praxis"),
            BlobReference.From(VideoFile(version)),
            VideoDuration.From(754))) is ChapterIdentifier).ShouldBeTrue();
        (version.SetBlueprint(
            new TestBlueprint(QuestionCount.From(1), ScorePercent.From(80), RecurrenceInterval.Yearly),
            Author) is Unit).ShouldBeTrue();
        var question = version.AddQuestion(
            QuestionIdentifier.New(),
            SingleChoice(text),
            AnswerOptionIdentifier.New).ShouldSucceed();
        (version.ApproveQuestion(question, Author, AuthorsName, Now) is Unit).ShouldBeTrue();
        (version.Describe(CourseVersionBuilder.DefaultDescription) is Unit).ShouldBeTrue();
        (version.SubmitForReview(Author) is Unit).ShouldBeTrue();
        return version;
    }

    /// <summary>A version with a text chapter, then the given number of PDF chapters, and one approved question, submitted by the author.</summary>
    private static CourseVersion InReviewWithPdfs(
        int count,
        out List<ChapterIdentifier> pdfs)
    {
        var version = DraftWithChapter(out var text);
        pdfs = [];
        for (var index = 0; index < count; index++)
        {
            var pdf = ChapterIdentifier.New();
            pdfs.Add(pdf);
            (version.AddChapter(Chapter.OfPdf(
                pdf,
                ChapterTitle.From($"Merkblatt {index + 1}"),
                BlobReference.From($"course-versions/{version.Id.Value:D}/{pdf.Value:D}.pdf"),
                PdfTextExtraction.NoText,
                null)) is ChapterIdentifier).ShouldBeTrue();
        }

        (version.SetBlueprint(
            new TestBlueprint(QuestionCount.From(1), ScorePercent.From(80), RecurrenceInterval.Yearly),
            Author) is Unit).ShouldBeTrue();
        var question = version.AddQuestion(
            QuestionIdentifier.New(),
            SingleChoice(text),
            AnswerOptionIdentifier.New).ShouldSucceed();
        (version.ApproveQuestion(question, Author, AuthorsName, Now) is Unit).ShouldBeTrue();
        (version.Describe(CourseVersionBuilder.DefaultDescription) is Unit).ShouldBeTrue();
        (version.SubmitForReview(Author) is Unit).ShouldBeTrue();
        return version;
    }

    private Task<Result<EditorialRepublishedEventsDto>> RepublishAsync() =>
        new RepublishCourseVersionsHandler(
            store,
            store,
            urls,
            writes,
            new InMemoryRepublishLock(),
            NullLogger<RepublishCourseVersionsHandler>.Instance)
            .HandleAsync(new RepublishCourseVersions(Author), TestContext.Current.CancellationToken);

    /// <summary>A new course's first version, published through the handler by the reviewer.</summary>
    private async Task<CourseVersion> PublishedAsync(string title)
    {
        var version = InReview(title);
        store.Stored.Add(version);
        await PublishAsync(version);
        return version;
    }

    /// <summary>The next version of a published one, drafted, submitted and published through the handlers; it supersedes the other.</summary>
    private async Task<CourseVersion> PublishedNextAsync(CourseVersion published)
    {
        var drafted = await new DraftNextVersionHandler(store, store, store).HandleAsync(
            new DraftNextVersion(published.Id, Author),
            TestContext.Current.CancellationToken);
        (drafted is CourseVersionIdentifier).ShouldBeTrue();
        var next = store.Stored.Single(version => version.Id == drafted.ShouldSucceed());
        next.Describe(CourseVersionBuilder.DefaultDescription).ShouldSucceed();
        next.SubmitForReview(Author).ShouldSucceed();
        await PublishAsync(next);
        return next;
    }

    private async Task PublishAsync(CourseVersion version)
    {
        var published = await new PublishCourseVersionHandler(
            store,
            store,
            publishUrls,
            writes,
            ReviewSettings.Default,
            time,
            NullLogger<PublishCourseVersionHandler>.Instance)
            .HandleAsync(new PublishCourseVersion(version.Id, Reviewer), TestContext.Current.CancellationToken);
        (published is Unit).ShouldBeTrue();
        version.Status.ShouldBe(CourseVersionStatus.Published);
    }

    private async Task RetiredAsync(CourseVersion version)
    {
        var retired = await new RetireCourseVersionHandler(
            store,
            store,
            time,
            NullLogger<RetireCourseVersionHandler>.Instance).HandleAsync(
            new RetireCourseVersion(version.Id, Reviewer),
            TestContext.Current.CancellationToken);
        (retired is Unit).ShouldBeTrue();
        version.Status.ShouldBe(CourseVersionStatus.Retired);
    }
}

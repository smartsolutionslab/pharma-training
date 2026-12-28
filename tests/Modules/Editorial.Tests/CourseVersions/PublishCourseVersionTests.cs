using Microsoft.Extensions.Logging.Abstractions;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using System.Net;
using Microsoft.Extensions.Time.Testing;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Contracts;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.PublishCourseVersion;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.IntegrationEvents;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using static SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions.CourseVersionBuilder;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;

/// <summary>
/// An editor publishes a version in review once every question is approved; with four eyes, not the one who submitted
/// it. Publishing supersedes the course's published version in the same save, and only a publish that succeeds does.
/// </summary>
public class PublishCourseVersionTests
{
    private static readonly DateTimeOffset Start = new(2027, 4, 1, 10, 15, 0, TimeSpan.Zero);

    private readonly InMemoryCourseVersionStore store = new();
    private readonly FakeTimeProvider time;
    private readonly FakeBlobUrls urls;
    private readonly InMemoryBlobWrites writes = new();

    public PublishCourseVersionTests()
    {
        time = new FakeTimeProvider(Start);
        urls = new FakeBlobUrls(time);
    }

    [Fact]
    public async Task A_reviewed_version_is_published_by_the_caller_at_the_current_time()
    {
        var version = InReview();
        store.Stored.Add(version);

        var published = await Handler(ReviewSettings.Default).HandleAsync(
            new PublishCourseVersion(version.Id, Reviewer),
            TestContext.Current.CancellationToken);

        (published is Unit).ShouldBeTrue();
        version.Status.ShouldBe(CourseVersionStatus.Published);
        version.PublishedBy.ShouldBe(Reviewer);
        version.PublishedAt.ShouldBe(Timestamp.From(Start));
        store.Commits.ShouldBe(1);
    }

    [Fact]
    public async Task Publishing_supersedes_the_published_version_of_the_same_course()
    {
        var first = Published();
        var next = NextInReview(first);
        store.Stored.AddRange([first, next]);

        var published = await Handler(ReviewSettings.Default).HandleAsync(
            new PublishCourseVersion(next.Id, Reviewer),
            TestContext.Current.CancellationToken);

        (published is Unit).ShouldBeTrue();
        first.Status.ShouldBe(CourseVersionStatus.Superseded);
        next.Status.ShouldBe(CourseVersionStatus.Published);
        store.Commits.ShouldBe(1);
    }

    [Fact]
    public async Task Publishing_leaves_other_courses_published_versions_alone()
    {
        var other = Published("Arzneimittelsicherheit 2027");
        var version = InReview();
        store.Stored.AddRange([other, version]);

        var published = await Handler(ReviewSettings.Default).HandleAsync(
            new PublishCourseVersion(version.Id, Reviewer),
            TestContext.Current.CancellationToken);

        (published is Unit).ShouldBeTrue();
        other.Status.ShouldBe(CourseVersionStatus.Published);
        version.Status.ShouldBe(CourseVersionStatus.Published);
    }

    [Fact]
    public async Task With_four_eyes_on_the_submitter_cannot_publish()
    {
        var first = Published();
        var next = NextInReview(first);
        store.Stored.AddRange([first, next]);

        var published = await Handler(new ReviewSettings { Policy = ReviewPolicy.FourEyes }).HandleAsync(
            new PublishCourseVersion(next.Id, Author),
            TestContext.Current.CancellationToken);

        published.ShouldBeRefused().Code.ShouldBe("editorial.four-eyes");
        published.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.Forbidden);
        next.Status.ShouldBe(CourseVersionStatus.InReview);
        next.PublishedBy.ShouldBeNull();
        first.Status.ShouldBe(CourseVersionStatus.Published);
        store.Commits.ShouldBe(0);
        store.Published.ShouldBeEmpty();
    }

    /// <summary>The owner's decision of 2026-11-22: under four eyes no one who approved a question publishes; forbidden, like the submitter.</summary>
    [Fact]
    public async Task With_four_eyes_on_an_editor_who_approved_a_question_cannot_publish()
    {
        var version = InReviewWithASecondApprover(Approver);
        store.Stored.Add(version);

        var published = await Handler(new ReviewSettings { Policy = ReviewPolicy.FourEyes }).HandleAsync(
            new PublishCourseVersion(version.Id, Approver),
            TestContext.Current.CancellationToken);

        (published is ApiError).ShouldBeTrue("an editor who approved one of the version's questions published it under four eyes");
        published.ShouldBeRefused().Code.ShouldBe("editorial.publisher-approved-questions");
        published.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.Forbidden);
        version.Status.ShouldBe(CourseVersionStatus.InReview);
        version.PublishedBy.ShouldBeNull();
        store.Commits.ShouldBe(0);
        store.Published.ShouldBeEmpty();
    }

    /// <summary>
    /// The owner's decision of 2026-11-23 (#246): under four eyes the editor who last changed the test blueprint does not
    /// publish; forbidden as the submitter, and nothing is saved, announced, signed or superseded.
    /// </summary>
    [Fact]
    public async Task With_four_eyes_on_the_editor_who_last_changed_the_blueprint_cannot_publish()
    {
        var first = Published();
        var next = first.DraftNext(
            CourseVersionIdentifier.New(),
            Author,
            ChapterIdentifier.New,
            QuestionIdentifier.New,
            AnswerOptionIdentifier.New).ShouldSucceed();
        (next.SetBlueprint(
            new TestBlueprint(QuestionCount.From(1), ScorePercent.From(81), RecurrenceInterval.Yearly),
            Approver) is Unit).ShouldBeTrue();
        (next.ApproveQuestion(
            next.Questions.ShouldHaveSingleItem().Id,
            Author,
            AuthorsName,
            Now) is Unit).ShouldBeTrue();
        (next.Describe(CourseVersionBuilder.DefaultDescription) is Unit).ShouldBeTrue();
        (next.SubmitForReview(Author) is Unit).ShouldBeTrue();
        store.Stored.AddRange([first, next]);

        var published = await Handler(new ReviewSettings { Policy = ReviewPolicy.FourEyes }).HandleAsync(
            new PublishCourseVersion(next.Id, Approver),
            TestContext.Current.CancellationToken);

        (published is ApiError).ShouldBeTrue("the editor who last changed the test blueprint published the version under four eyes");
        published.ShouldBeRefused().Code.ShouldBe("editorial.four-eyes");
        published.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.Forbidden);
        next.Status.ShouldBe(CourseVersionStatus.InReview);
        next.PublishedBy.ShouldBeNull();
        first.Status.ShouldBe(CourseVersionStatus.Published);
        store.Commits.ShouldBe(0);
        store.Published.ShouldBeEmpty();
        urls.Reads.ShouldBeEmpty();
    }

    [Fact]
    public async Task With_four_eyes_on_another_editor_publishes()
    {
        var version = InReview();
        store.Stored.Add(version);

        var published = await Handler(new ReviewSettings { Policy = ReviewPolicy.FourEyes }).HandleAsync(
            new PublishCourseVersion(version.Id, Reviewer),
            TestContext.Current.CancellationToken);

        (published is Unit).ShouldBeTrue();
        version.Status.ShouldBe(CourseVersionStatus.Published);
        version.PublishedBy.ShouldBe(Reviewer);
        store.Commits.ShouldBe(1);
    }

    [Fact]
    public async Task With_four_eyes_off_the_submitter_publishes()
    {
        var version = InReview();
        store.Stored.Add(version);

        var published = await Handler(new ReviewSettings { Policy = ReviewPolicy.SingleEditor }).HandleAsync(
            new PublishCourseVersion(version.Id, Author),
            TestContext.Current.CancellationToken);

        (published is Unit).ShouldBeTrue();
        version.Status.ShouldBe(CourseVersionStatus.Published);
        version.PublishedBy.ShouldBe(Author);
        store.Commits.ShouldBe(1);
    }

    [Fact]
    public async Task A_version_with_an_unapproved_question_is_not_published()
    {
        var first = Published();
        var next = first.DraftNext(
            CourseVersionIdentifier.New(),
            Author,
            ChapterIdentifier.New,
            QuestionIdentifier.New,
            AnswerOptionIdentifier.New).ShouldSucceed();
        var chapter = next.Chapters.ShouldHaveSingleItem().Id;
        (next.ReplaceChapter(
            TextChapter(chapter, "Händehygiene", "Neu: vor und nach …"),
            Author) is Unit).ShouldBeTrue();
        (next.Describe(CourseVersionBuilder.DefaultDescription) is Unit).ShouldBeTrue();
        (next.SubmitForReview(Author) is Unit).ShouldBeTrue();
        store.Stored.AddRange([first, next]);

        var published = await Handler(ReviewSettings.Default).HandleAsync(
            new PublishCourseVersion(next.Id, Reviewer),
            TestContext.Current.CancellationToken);

        published.ShouldBeRefused().Code.ShouldBe("editorial.question-not-approved");
        published.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.Conflict);
        next.Status.ShouldBe(CourseVersionStatus.InReview);
        first.Status.ShouldBe(CourseVersionStatus.Published);
        store.Commits.ShouldBe(0);
        store.Published.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_draft_is_not_published()
    {
        var version = ReadyToSubmit();
        store.Stored.Add(version);

        var published = await Handler(ReviewSettings.Default).HandleAsync(
            new PublishCourseVersion(version.Id, Reviewer),
            TestContext.Current.CancellationToken);

        published.ShouldBeRefused().Code.ShouldBe("editorial.not-in-review");
        published.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.Conflict);
        version.Status.ShouldBe(CourseVersionStatus.Draft);
        store.Commits.ShouldBe(0);
        store.Published.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_version_that_does_not_exist_is_not_found()
    {
        var published = await Handler(ReviewSettings.Default).HandleAsync(
            new PublishCourseVersion(CourseVersionIdentifier.New(), Reviewer),
            TestContext.Current.CancellationToken);

        published.ShouldBeRefused().Code.ShouldBe("editorial.course-version-not-found");
        published.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.NotFound);
        store.Commits.ShouldBe(0);
        store.Published.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_publish_that_lost_a_race_answers_changed()
    {
        var version = InReview();
        store.Stored.Add(version);
        var lostRace = Substitute.For<IEditorialUnitOfWork>();
        lostRace.TryCommitAsync(Arg.Any<CancellationToken>()).Returns(LostRaces.VersionMovedOn());

        var published = await new PublishCourseVersionHandler(
            store,
            lostRace,
            urls,
            writes,
            ReviewSettings.Default,
            time,
            NullLogger<PublishCourseVersionHandler>.Instance)
            .HandleAsync(new PublishCourseVersion(version.Id, Reviewer), TestContext.Current.CancellationToken);

        published.ShouldBeRefused().ShouldBe(new CourseVersionChanged(version.Id.Value));
        published.ShouldBeRefused().Code.ShouldBe("editorial.course-version-changed");
        published.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task A_published_version_is_announced_once_as_a_course_version_and_once_as_a_test_definition()
    {
        var version = InReview();
        store.Stored.Add(version);

        var published = await Handler(ReviewSettings.Default).HandleAsync(
            new PublishCourseVersion(version.Id, Reviewer),
            TestContext.Current.CancellationToken);

        (published is Unit).ShouldBeTrue();
        store.Published.Count(announced => announced is not CourseContentIndexRequestedV1).ShouldBe(
            2,
            "V3 and test definition V2 (#547), and nothing unbounded (#553)");
        store.Published.OfType<CourseVersionPublishedV3>().ShouldHaveSingleItem().CourseVersionId.ShouldBe(version.Id.Value);
        store.Published.OfType<TestDefinitionPublishedV2>().ShouldHaveSingleItem().CourseVersionId.ShouldBe(version.Id.Value);
        store.Commits.ShouldBe(1);
    }

    /// <summary>
    /// #553: V1, V2 and test definition V1 carry a version's chapters and questions in the message, so a large version
    /// exceeds what Service Bus Standard accepts; nothing consumes them since #547, and a publish sends none of them.
    /// </summary>
    [Fact]
    public async Task A_publish_sends_no_course_version_v1_or_v2_and_no_test_definition_v1()
    {
        var version = InReviewWithFiles(out _, out _);
        store.Stored.Add(version);

        var published = await Handler(ReviewSettings.Default).HandleAsync(
            new PublishCourseVersion(version.Id, Reviewer),
            TestContext.Current.CancellationToken);

        (published is Unit).ShouldBeTrue();
        var types = store.Published.Select(announced => announced.GetType()).ToList();
        types.ShouldNotContain(typeof(CourseVersionPublishedV1));
        types.ShouldNotContain(typeof(CourseVersionPublishedV2));
        types.ShouldNotContain(typeof(TestDefinitionPublishedV1));
    }

    /// <summary>The superseded predecessor was announced when it was published; superseding it announces nothing of it.</summary>
    [Fact]
    public async Task Publishing_the_next_version_announces_only_the_next_version()
    {
        var first = Published();
        var next = NextInReview(first);
        store.Stored.AddRange([first, next]);

        var published = await Handler(ReviewSettings.Default).HandleAsync(
            new PublishCourseVersion(next.Id, Reviewer),
            TestContext.Current.CancellationToken);

        (published is Unit).ShouldBeTrue();
        store.Published.OfType<CourseVersionPublishedV3>().ShouldHaveSingleItem().CourseVersionId.ShouldBe(next.Id.Value);
        store.Published.OfType<TestDefinitionPublishedV2>().ShouldHaveSingleItem().CourseVersionId.ShouldBe(next.Id.Value);
    }

    /// <summary>#616: the course's published content changed, so its passages are indexed again, in the publish's save.</summary>
    [Fact]
    public async Task Publishing_requests_the_course_content_index_with_the_course_id_in_the_same_commit()
    {
        var version = InReview();
        store.Stored.Add(version);

        var published = await Handler(ReviewSettings.Default).HandleAsync(
            new PublishCourseVersion(version.Id, Reviewer),
            TestContext.Current.CancellationToken);

        (published is Unit).ShouldBeTrue();
        var commit = store.PublishedPerCommit.ShouldHaveSingleItem();
        commit.OfType<CourseContentIndexRequestedV1>().ShouldHaveSingleItem().CourseId.ShouldBe(version.Course.Value);
        commit.OfType<CourseVersionPublishedV3>().ShouldHaveSingleItem().CourseVersionId.ShouldBe(version.Id.Value);
    }

    /// <summary>#616: the request goes to the unit of work like the announcements, so a lost race sends it neither.</summary>
    [Fact]
    public async Task A_publish_that_lost_a_race_requests_no_course_content_index()
    {
        var version = InReview();
        store.Stored.Add(version);
        var lostRace = Substitute.For<IEditorialUnitOfWork>();
        lostRace.TryCommitAsync(Arg.Any<CancellationToken>()).Returns(LostRaces.VersionMovedOn());

        var published = await new PublishCourseVersionHandler(
            store,
            lostRace,
            urls,
            writes,
            ReviewSettings.Default,
            time,
            NullLogger<PublishCourseVersionHandler>.Instance)
            .HandleAsync(new PublishCourseVersion(version.Id, Reviewer), TestContext.Current.CancellationToken);

        published.ShouldBeRefused().ShouldBe(new CourseVersionChanged(version.Id.Value));
        await lostRace.Received(1).PublishAsync(
            Arg.Is<CourseContentIndexRequestedV1>(requested => requested.CourseId == version.Course.Value));
        await lostRace.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
        store.Published.ShouldBeEmpty();
    }

    /// <summary>The events go to the unit of work, never around it, so a lost race saves and sends neither (ADR 0002).</summary>
    [Fact]
    public async Task A_publish_that_lost_a_race_announces_nothing()
    {
        var version = InReview();
        store.Stored.Add(version);
        var lostRace = Substitute.For<IEditorialUnitOfWork>();
        lostRace.TryCommitAsync(Arg.Any<CancellationToken>()).Returns(LostRaces.VersionMovedOn());

        var published = await new PublishCourseVersionHandler(
            store,
            lostRace,
            urls,
            writes,
            ReviewSettings.Default,
            time,
            NullLogger<PublishCourseVersionHandler>.Instance)
            .HandleAsync(new PublishCourseVersion(version.Id, Reviewer), TestContext.Current.CancellationToken);

        published.ShouldBeRefused().ShouldBe(new CourseVersionChanged(version.Id.Value));
        await lostRace.Received(1).PublishAsync(Arg.Any<CourseVersionPublishedV3>());
        await lostRace.Received(1).PublishAsync(Arg.Any<TestDefinitionPublishedV2>());
        await lostRace.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
        store.Published.ShouldBeEmpty();
    }

    /// <summary>
    /// #41: Learning copies each file from a read URL Editorial signs on its own blob, for the longest a URL lives, to be
    /// shown inline with its kind's type; the files go out in the publish's unit of work, beside the version.
    /// </summary>
    [Fact]
    public async Task Publishing_a_version_with_files_signs_a_fifteen_minute_inline_read_url_per_file_and_publishes_them_beside_the_version()
    {
        var version = InReviewWithFiles(out var pdf, out var video);
        store.Stored.Add(version);
        var pdfFile = BlobName.From(PdfFile(version));
        var videoFile = BlobName.From(VideoFile(version));
        var lifetime = BlobUrlLifetime.From(BlobUrlLifetime.Maximum);

        var published = await Handler(ReviewSettings.Default).HandleAsync(
            new PublishCourseVersion(version.Id, Reviewer),
            TestContext.Current.CancellationToken);

        (published is Unit).ShouldBeTrue();
        urls.ReadsBesideContent.ShouldBe(
        [
            (pdfFile, lifetime, BlobReadHeaders.Inline("application/pdf")),
            (videoFile, lifetime, BlobReadHeaders.Inline("video/mp4")),
        ]);
        urls.Uploads.ShouldBeEmpty();
        var released = store.Published.OfType<ChapterFilesReleasedV1>().ShouldHaveSingleItem();
        released.CourseVersionId.ShouldBe(version.Id.Value);
        var pdfUrl = urls.UrlFor(pdfFile, lifetime, "r");
        var videoUrl = urls.UrlFor(videoFile, lifetime, "r");
        IReadOnlyList<ReleasedChapterFileV1> expected =
        [
            new ReleasedChapterFileV1(pdf.Value, ChapterKindV1.Pdf, pdfUrl.Url, Start.AddMinutes(15)),
            new ReleasedChapterFileV1(video.Value, ChapterKindV1.Video, videoUrl.Url, Start.AddMinutes(15)),
        ];
        released.Files.ShouldBe(expected);
        store.Published.OfType<CourseVersionPublishedV3>().ShouldHaveSingleItem().CourseVersionId.ShouldBe(version.Id.Value);
        store.Published.OfType<TestDefinitionPublishedV2>().ShouldHaveSingleItem().CourseVersionId.ShouldBe(version.Id.Value);
        store.Published.Count(announced => announced is not CourseContentIndexRequestedV1).ShouldBe(
            3,
            "V3, test definition V2 (#547) and the file release, and nothing unbounded (#553)");
        store.Commits.ShouldBe(1);
    }

    /// <summary>
    /// #554: one release carries at most twenty files, so a version with many PDF or video chapters releases them across
    /// several, in chapter order, each chapter once, all in the publish's one commit; one message never grows with the
    /// version past Service Bus Standard's 256 KB.
    /// </summary>
    [Fact]
    public async Task A_version_with_more_files_than_one_release_holds_releases_them_in_order_across_several_in_one_commit()
    {
        var version = InReviewWithPdfs(45, out var pdfs);
        store.Stored.Add(version);

        var published = await Handler(ReviewSettings.Default).HandleAsync(
            new PublishCourseVersion(version.Id, Reviewer),
            TestContext.Current.CancellationToken);

        (published is Unit).ShouldBeTrue();
        var releases = store.Published.OfType<ChapterFilesReleasedV1>().ToList();
        releases.Select(release => release.Files.Count).ShouldBe([20, 20, 5]);
        releases.ShouldAllBe(release => release.CourseVersionId == version.Id.Value);
        releases.SelectMany(release => release.Files).Select(file => file.ChapterId).ShouldBe(pdfs.Select(pdf => pdf.Value));
        store.Commits.ShouldBe(1);
    }

    /// <summary>#554: exactly twenty files still go out as one release.</summary>
    [Fact]
    public async Task A_version_with_exactly_twenty_files_releases_them_in_one()
    {
        var version = InReviewWithPdfs(20, out var pdfs);
        store.Stored.Add(version);

        var published = await Handler(ReviewSettings.Default).HandleAsync(
            new PublishCourseVersion(version.Id, Reviewer),
            TestContext.Current.CancellationToken);

        (published is Unit).ShouldBeTrue();
        store.Published.OfType<ChapterFilesReleasedV1>().ShouldHaveSingleItem().Files.Select(file => file.ChapterId).ShouldBe(pdfs.Select(pdf => pdf.Value));
    }

    [Fact]
    public async Task Publishing_a_text_only_version_releases_no_files()
    {
        var version = InReview();
        store.Stored.Add(version);

        var published = await Handler(ReviewSettings.Default).HandleAsync(
            new PublishCourseVersion(version.Id, Reviewer),
            TestContext.Current.CancellationToken);

        (published is Unit).ShouldBeTrue();
        urls.ReadsBesideContent.ShouldBeEmpty();
        store.Published.OfType<ChapterFilesReleasedV1>().ShouldBeEmpty();
        store.Published.Count(announced => announced is not CourseContentIndexRequestedV1).ShouldBe(
            2,
            "V3 and test definition V2 (#547); V1, V2 and test definition V1 no longer go out (#553)");
    }

    /// <summary>
    /// The outbox opens its transaction with the first publish, so every read URL is signed before it: signing, which may
    /// ask the storage service for a key, never runs inside the transaction that holds the version's rows.
    /// </summary>
    [Fact]
    public async Task Every_read_url_is_signed_before_the_first_event_is_published()
    {
        var version = InReviewWithFiles(out _, out _);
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
        unitOfWork.TryCommitAsync(Arg.Any<CancellationToken>()).Returns(Unit.Value);

        var published = await new PublishCourseVersionHandler(
            store,
            unitOfWork,
            signer,
            new InMemoryBlobWrites(),
            ReviewSettings.Default,
            time,
            NullLogger<PublishCourseVersionHandler>.Instance)
            .HandleAsync(new PublishCourseVersion(version.Id, Reviewer), TestContext.Current.CancellationToken);

        (published is Unit).ShouldBeTrue();
        calls.ShouldBe(
            ["sign", "sign", "sign", "sign", "publish", "publish", "publish", "publish"],
            "the two files', the content's and the test definition's URLs, then V1, V2, V3, the test as V1 and V2, the files and the index request");
    }

    /// <summary>A read URL is a bearer credential: a publish that is refused signs none, and sends no file.</summary>
    [Fact]
    public async Task A_refused_publish_signs_and_releases_nothing()
    {
        var version = InReviewWithFiles(out _, out _);
        store.Stored.Add(version);

        var published = await Handler(new ReviewSettings { Policy = ReviewPolicy.FourEyes }).HandleAsync(
            new PublishCourseVersion(version.Id, Author),
            TestContext.Current.CancellationToken);

        published.ShouldBeRefused().Code.ShouldBe("editorial.four-eyes");
        urls.Reads.ShouldBeEmpty();
        writes.Writes.ShouldBeEmpty();
        store.Published.ShouldBeEmpty();
        store.Commits.ShouldBe(0);
    }

    /// <summary>
    /// #547: the chapters travel by claim check. The document Editorial writes holds every chapter of the version, in
    /// order, with its text, kind, duration and file, as V1 and V2 carry them.
    /// </summary>
    [Fact]
    public async Task The_content_document_holds_every_chapter_in_order_with_its_text()
    {
        var version = InReviewWithFiles(out var pdf, out var video);
        var text = version.Chapters[0].Id;
        store.Stored.Add(version);

        var published = await Handler(ReviewSettings.Default).HandleAsync(
            new PublishCourseVersion(version.Id, Reviewer),
            TestContext.Current.CancellationToken);

        (published is Unit).ShouldBeTrue();
        var (_, bytes, contentType, _) = writes.ContentWrites.ShouldHaveSingleItem("one content document per publish");
        contentType.ShouldBe("application/json");
        var content = ContentDocuments.Deserialize<CourseVersionContentV1>(bytes);
        content.CourseVersionId.ShouldBe(version.Id.Value);
        content.Chapters.Select(chapter => chapter.ChapterId).ShouldBe([text.Value, pdf.Value, video.Value]);
        content.Chapters.Select(chapter => chapter.Position).ShouldBe([1, 2, 3]);
        content.Chapters.Select(chapter => chapter.Title).ShouldBe(["Händehygiene", "Merkblatt", "Praxis"]);
        content.Chapters.Select(chapter => chapter.Kind).ShouldBe([ChapterKindV1.Text, ChapterKindV1.Pdf, ChapterKindV1.Video]);
        content.Chapters.Select(chapter => chapter.VideoDurationSeconds).ShouldBe([null, null, 754]);
        content.Chapters.Select(chapter => chapter.Text).ShouldBe(["Hände vor und nach …", null, null]);
        content.Chapters.Select(chapter => chapter.File).ShouldBe([null, PdfFile(version), VideoFile(version)]);
    }

    /// <summary>
    /// #547, docs/adr/0054: the document lies under a name that holds its SHA-256, in the version's published folder, and is
    /// written before the first publish opens the outbox's transaction.
    /// </summary>
    [Fact]
    public async Task The_content_is_written_under_its_hash_before_the_first_event_is_published()
    {
        var version = InReview();
        store.Stored.Add(version);
        List<string> calls = [];
        List<(BlobName Name, byte[] Content)> written = [];
        var blobs = Substitute.For<IBlobWrites>();
        blobs.CreateAsync(Arg.Any<BlobName>(), Arg.Any<BinaryData>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                calls.Add("write");
                written.Add((call.Arg<BlobName>(), call.Arg<BinaryData>().ToArray()));
                return BlobWriteOutcome.Created;
            });
        var unitOfWork = Substitute.For<IEditorialUnitOfWork>();
        unitOfWork.When(work => work.PublishAsync(Arg.Any<IntegrationEvent>())).Do(_ => calls.Add("publish"));
        unitOfWork.TryCommitAsync(Arg.Any<CancellationToken>()).Returns(Unit.Value);

        var published = await new PublishCourseVersionHandler(
            store,
            unitOfWork,
            urls,
            blobs,
            ReviewSettings.Default,
            time,
            NullLogger<PublishCourseVersionHandler>.Instance)
            .HandleAsync(new PublishCourseVersion(version.Id, Reviewer), TestContext.Current.CancellationToken);

        (published is Unit).ShouldBeTrue();
        calls.ShouldBe(
            ["write", "write", "publish", "publish", "publish"],
            "the content and the test definition, then V1, V2, V3, the test as V1 and V2, and the index request");
        var (name, content) = written.Where(write => write.Name.Value.Contains(
            "/published/content-",
            StringComparison.Ordinal)).ShouldHaveSingleItem();
        name.ShouldBe(BlobName.From($"course-versions/{version.Id.Value:D}/published/content-{ContentDocuments.Sha256Of(content)}.json"));
    }

    /// <summary>
    /// #547: V3 carries V2's fields without the chapters, and the claim check: the hash of the bytes written and a read
    /// URL Editorial signed on that blob for fifteen minutes, as an attachment of type application/json.
    /// </summary>
    [Fact]
    public async Task V3_carries_the_hash_of_the_written_content_and_a_fifteen_minute_read_url_on_it()
    {
        var version = InReview();
        store.Stored.Add(version);
        var lifetime = BlobUrlLifetime.From(BlobUrlLifetime.Maximum);

        var published = await Handler(ReviewSettings.Default).HandleAsync(
            new PublishCourseVersion(version.Id, Reviewer),
            TestContext.Current.CancellationToken);

        (published is Unit).ShouldBeTrue();
        var (name, bytes, _, _) = writes.ContentWrites.ShouldHaveSingleItem();
        var hash = ContentDocuments.Sha256Of(bytes);
        urls.Reads.ShouldContain((name, lifetime, BlobReadHeaders.Attachment("application/json")));
        var announced = store.Published.OfType<CourseVersionPublishedV3>().ShouldHaveSingleItem();
        announced.CourseId.ShouldBe(version.Course.Value);
        announced.CourseVersionId.ShouldBe(version.Id.Value);
        announced.VersionNumber.ShouldBe(1);
        announced.Title.ShouldBe("Hygiene 2027");
        announced.ValidityMonths.ShouldBe(version.Blueprint.Validity.Value);
        announced.Description.ShouldBe(CourseVersionBuilder.DefaultDescription.Value);
        var expected = new ContentReleaseV1(
            hash,
            urls.UrlFor(name, lifetime, "r").Url,
            Start.AddMinutes(15));
        announced.Content.ShouldBe(expected);
    }

    /// <summary>docs/adr/0054, #553: V3, then test definition V2, then the file release, in one commit.</summary>
    [Fact]
    public async Task V3_test_definition_v2_and_the_file_release_are_published_in_that_order_in_one_commit()
    {
        var version = InReviewWithFiles(out _, out _);
        store.Stored.Add(version);

        var published = await Handler(ReviewSettings.Default).HandleAsync(
            new PublishCourseVersion(version.Id, Reviewer),
            TestContext.Current.CancellationToken);

        (published is Unit).ShouldBeTrue();
        store.PublishedPerCommit.ShouldHaveSingleItem().Where(announced => announced is not CourseContentIndexRequestedV1).Select(announced => announced.GetType()).ShouldBe(
        [
            typeof(CourseVersionPublishedV3),
            typeof(TestDefinitionPublishedV2),
            typeof(ChapterFilesReleasedV1),
        ]);
    }

    /// <summary>
    /// #547: the content is written before the commit, so a publish whose save lost its race may leave it written; V3
    /// goes to the unit of work like every other event, and nothing is sent.
    /// </summary>
    [Fact]
    public async Task A_publish_that_lost_a_race_leaves_the_content_written_and_sends_no_v3()
    {
        var version = InReview();
        store.Stored.Add(version);
        var lostRace = Substitute.For<IEditorialUnitOfWork>();
        lostRace.TryCommitAsync(Arg.Any<CancellationToken>()).Returns(LostRaces.VersionMovedOn());

        var published = await new PublishCourseVersionHandler(
            store,
            lostRace,
            urls,
            writes,
            ReviewSettings.Default,
            time,
            NullLogger<PublishCourseVersionHandler>.Instance)
            .HandleAsync(new PublishCourseVersion(version.Id, Reviewer), TestContext.Current.CancellationToken);

        published.ShouldBeRefused().ShouldBe(new CourseVersionChanged(version.Id.Value));
        writes.ContentWrites.ShouldHaveSingleItem().Outcome.ShouldBe(BlobWriteOutcome.Created);
        await lostRace.Received(1).PublishAsync(Arg.Any<CourseVersionPublishedV3>());
        await lostRace.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
        store.Published.ShouldBeEmpty();
    }

    /// <summary>
    /// #547: the questions travel by claim check too. The test definition document Editorial writes holds every question
    /// of the version with its options and solutions, exactly as test definition V1 carries them, and nothing else.
    /// </summary>
    [Fact]
    public async Task The_test_definition_document_holds_every_question_with_its_options_and_solutions()
    {
        var version = InReviewWithFiles(out _, out _);
        store.Stored.Add(version);
        var question = version.Questions.ShouldHaveSingleItem();

        var published = await Handler(ReviewSettings.Default).HandleAsync(
            new PublishCourseVersion(version.Id, Reviewer),
            TestContext.Current.CancellationToken);

        (published is Unit).ShouldBeTrue();
        var (_, bytes, contentType, _) = writes.TestDefinitionWrites.ShouldHaveSingleItem("one test definition document per publish");
        contentType.ShouldBe("application/json");
        var document = ContentDocuments.Deserialize<TestDefinitionContentV1>(bytes);
        document.CourseVersionId.ShouldBe(version.Id.Value);
        var stored = document.Questions.ShouldHaveSingleItem();
        stored.QuestionId.ShouldBe(question.Id.Value);
        stored.Text.ShouldBe(question.Text.Value);
        stored.Options.Select(option => option.AnswerOptionId).ShouldBe([.. question.Options.Select(option => option.Id.Value)]);
        stored.Options.Select(option => option.IsCorrect).ShouldBe([.. question.Options.Select(option => option.Correctness == Correctness.Correct)]);
        bytes.ShouldBe(
            ContentDocuments.Serialize(version.ToTestDefinitionContentV1()),
            "the document is the version's questions, serialized by ContentDocuments");
    }

    /// <summary>
    /// #547, docs/adr/0054: the test definition lies under a name that holds its SHA-256, in the version's published
    /// folder beside the content, and is written before the first publish opens the outbox's transaction.
    /// </summary>
    [Fact]
    public async Task The_test_definition_is_written_under_its_hash_before_the_first_event_is_published()
    {
        var version = InReview();
        store.Stored.Add(version);
        List<string> calls = [];
        var unitOfWork = Substitute.For<IEditorialUnitOfWork>();
        unitOfWork.When(work => work.PublishAsync(Arg.Any<IntegrationEvent>())).Do(_ => calls.Add("publish"));
        unitOfWork.TryCommitAsync(Arg.Any<CancellationToken>()).Returns(Unit.Value);
        var blobs = Substitute.For<IBlobWrites>();
        blobs.CreateAsync(Arg.Any<BlobName>(), Arg.Any<BinaryData>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                calls.Add(call.Arg<BlobName>().Value.Contains(
                    "/published/test-definition-",
                    StringComparison.Ordinal) ? "write test definition" : "write");
                return writes.CreateAsync(
                    call.Arg<BlobName>(),
                    call.Arg<BinaryData>(),
                    call.Arg<string>(),
                    call.Arg<CancellationToken>());
            });

        var published = await new PublishCourseVersionHandler(
            store,
            unitOfWork,
            urls,
            blobs,
            ReviewSettings.Default,
            time,
            NullLogger<PublishCourseVersionHandler>.Instance)
            .HandleAsync(new PublishCourseVersion(version.Id, Reviewer), TestContext.Current.CancellationToken);

        (published is Unit).ShouldBeTrue();
        calls.IndexOf("write test definition").ShouldBeGreaterThanOrEqualTo(0, "the test definition was never written");
        calls.IndexOf("write test definition").ShouldBeLessThan(calls.IndexOf("publish"), string.Join(", ", calls));
        var (name, bytes, contentType, _) = writes.TestDefinitionWrites.ShouldHaveSingleItem();
        name.ShouldBe(BlobName.From($"course-versions/{version.Id.Value:D}/published/test-definition-{ContentDocuments.Sha256Of(bytes)}.json"));
        contentType.ShouldBe("application/json");
    }

    /// <summary>
    /// #547: test definition V2 carries test definition V1's fields without the questions, and the claim check: the hash
    /// of the bytes written and a read URL Editorial signed on that blob for fifteen minutes, as an attachment of type
    /// application/json.
    /// </summary>
    [Fact]
    public async Task Test_definition_v2_carries_the_hash_of_the_written_document_and_a_fifteen_minute_read_url_on_it()
    {
        var version = InReview();
        store.Stored.Add(version);
        var lifetime = BlobUrlLifetime.From(BlobUrlLifetime.Maximum);

        var published = await Handler(ReviewSettings.Default).HandleAsync(
            new PublishCourseVersion(version.Id, Reviewer),
            TestContext.Current.CancellationToken);

        (published is Unit).ShouldBeTrue();
        var (name, bytes, _, _) = writes.TestDefinitionWrites.ShouldHaveSingleItem();
        var hash = ContentDocuments.Sha256Of(bytes);
        urls.TestDefinitionReads.ShouldBe([(name, lifetime, BlobReadHeaders.Attachment("application/json"))]);
        var announced = store.Published.OfType<TestDefinitionPublishedV2>().ShouldHaveSingleItem();
        announced.CourseId.ShouldBe(version.Course.Value);
        announced.CourseVersionId.ShouldBe(version.Id.Value);
        announced.PassingScorePercent.ShouldBe(version.Blueprint.PassingScore.Value);
        announced.MaxAttempts.ShouldBe(3);
        var expected = new ContentReleaseV1(
            hash,
            urls.UrlFor(name, lifetime, "r").Url,
            Start.AddMinutes(15));
        announced.Questions.ShouldBe(expected);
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

    private PublishCourseVersionHandler Handler(ReviewSettings review) => new(
        store,
        store,
        urls,
        writes,
        review,
        time,
        NullLogger<PublishCourseVersionHandler>.Instance);
}

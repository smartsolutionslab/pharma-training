using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using System.Net;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.DraftNextVersion;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using static SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions.CourseVersionBuilder;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;

/// <summary>
/// An editor drafts the next version of a published one (E7): a draft of the same course numbered one higher, a copy
/// of its content with new ids whose approved questions stay approved until their chapter, they themselves or the
/// test's settings change. One successor per version: a second is refused
/// while the first exists.
/// </summary>
public class DraftNextVersionTests
{
    private static readonly PersonIdentifier Editor = PersonIdentifier.From(Guid.CreateVersion7());

    [Fact]
    public async Task The_next_version_of_a_published_one_is_stored_as_a_draft_numbered_one_higher_once_committed_and_its_id_answered()
    {
        var store = new InMemoryCourseVersionStore();
        var source = Published(out var chapter);
        store.Stored.Add(source);

        var drafted = await Handler(store, store).HandleAsync(
            new DraftNextVersion(source.Id, Editor),
            TestContext.Current.CancellationToken);

        (drafted is CourseVersionIdentifier).ShouldBeTrue();
        store.Stored.Count.ShouldBe(2);
        var next = store.Stored.Single(version => version.Id != source.Id);
        next.Id.ShouldBe(drafted.ShouldSucceed());
        next.Course.ShouldBe(source.Course);
        next.Number.ShouldBe(VersionNumber.From(2));
        next.Status.ShouldBe(CourseVersionStatus.Draft);
        next.CreatedBy.ShouldBe(Editor);
        next.Title.ShouldBe(source.Title);
        next.Blueprint.ShouldBe(source.Blueprint);
        var copiedChapter = next.Chapters.ShouldHaveSingleItem();
        copiedChapter.Id.ShouldNotBe(chapter);
        var copiedQuestion = next.Questions.ShouldHaveSingleItem();
        copiedQuestion.Id.ShouldNotBe(source.Questions.Single().Id);
        copiedQuestion.Chapter.ShouldBe(copiedChapter.Id);
        copiedQuestion.Review.ShouldBe(ReviewState.Approved);
        store.Commits.ShouldBe(1);
        source.Status.ShouldBe(CourseVersionStatus.Published);
    }

    [Fact]
    public async Task An_unknown_version_is_not_found()
    {
        var store = new InMemoryCourseVersionStore();

        var drafted = await Handler(store, store).HandleAsync(
            new DraftNextVersion(CourseVersionIdentifier.New(), Editor),
            TestContext.Current.CancellationToken);

        (drafted is ApiError).ShouldBeTrue();
        drafted.ShouldBeRefused().Code.ShouldBe("editorial.course-version-not-found");
        drafted.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.NotFound);
        store.Commits.ShouldBe(0);
    }

    /// <summary>Retired is left to the integration tests: <c>Retire</c>'s signature changes in #177.</summary>
    [Theory]
    [InlineData("Draft")]
    [InlineData("InReview")]
    [InlineData("Superseded")]
    public async Task A_version_that_is_not_published_has_no_next_one(string status)
    {
        var store = new InMemoryCourseVersionStore();
        var source = InState(status);
        store.Stored.Add(source);

        var drafted = await Handler(store, store).HandleAsync(
            new DraftNextVersion(source.Id, Editor),
            TestContext.Current.CancellationToken);

        (drafted is ApiError).ShouldBeTrue();
        drafted.ShouldBeRefused().Code.ShouldBe("editorial.not-published");
        drafted.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.Conflict);
        store.Stored.Count.ShouldBe(1);
        store.Commits.ShouldBe(0);
    }

    [Fact]
    public async Task A_second_next_version_of_one_version_is_refused_while_the_first_exists()
    {
        var store = new InMemoryCourseVersionStore();
        var source = Published();
        var existing = source.DraftNext(
            CourseVersionIdentifier.New(),
            Author,
            ChapterIdentifier.New,
            QuestionIdentifier.New,
            AnswerOptionIdentifier.New).ShouldSucceed();
        store.Stored.Add(source);
        store.Stored.Add(existing);

        var drafted = await Handler(store, store).HandleAsync(
            new DraftNextVersion(source.Id, Editor),
            TestContext.Current.CancellationToken);

        (drafted is ApiError).ShouldBeTrue();
        drafted.ShouldBeRefused().Code.ShouldBe("editorial.next-version-exists");
        drafted.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.Conflict);
        drafted.ShouldBeRefused().Message.ShouldBe("The next version of this course already exists; continue that one instead of drafting another.");
        store.Stored.Count.ShouldBe(2);
        store.Commits.ShouldBe(0);
    }

    [Fact]
    public async Task A_next_version_that_lost_the_race_is_told_the_version_changed()
    {
        var store = new InMemoryCourseVersionStore();
        var source = Published();
        store.Stored.Add(source);
        var lostRace = Substitute.For<IEditorialUnitOfWork>();
        lostRace.TryCommitAsync(Arg.Any<CancellationToken>()).Returns(LostRaces.VersionMovedOn());

        var drafted = await Handler(store, lostRace).HandleAsync(
            new DraftNextVersion(source.Id, Editor),
            TestContext.Current.CancellationToken);

        (drafted is ApiError).ShouldBeTrue();
        drafted.ShouldBeRefused().Code.ShouldBe("editorial.course-version-changed");
        drafted.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.Conflict);
    }

    /// <summary>
    /// The draft runs in the transaction that holds its copied reviewers (#115). A commit that lost aborts that
    /// transaction, so it is rolled back before the number is looked up again; otherwise the lookup would fail in the
    /// aborted transaction and answer 500 instead of 409.
    /// </summary>
    [Fact]
    public async Task A_next_version_that_lost_the_race_rolls_back_before_it_looks_the_number_up_again()
    {
        var store = new InMemoryCourseVersionStore();
        var source = Published();
        store.Stored.Add(source);
        var lostRace = Substitute.For<IEditorialUnitOfWork>();
        lostRace.TryCommitAsync(Arg.Any<CancellationToken>()).Returns(LostRaces.Deadlocked("40P01"));

        var drafted = await Handler(store, lostRace).HandleAsync(
            new DraftNextVersion(source.Id, Editor),
            TestContext.Current.CancellationToken);

        (drafted is ApiError).ShouldBeTrue();
        drafted.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.Conflict);
        await lostRace.Received(1).RollbackAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task The_next_version_is_saved_with_TryCommitAsync()
    {
        var store = new InMemoryCourseVersionStore();
        var source = Published();
        store.Stored.Add(source);
        var unitOfWork = Substitute.For<IEditorialUnitOfWork>();
        unitOfWork.TryCommitAsync(Arg.Any<CancellationToken>()).Returns(Unit.Value);

        var drafted = await Handler(store, unitOfWork).HandleAsync(
            new DraftNextVersion(source.Id, Editor),
            TestContext.Current.CancellationToken);

        (drafted is CourseVersionIdentifier).ShouldBeTrue();
        await unitOfWork.Received(1).TryCommitAsync(Arg.Any<CancellationToken>());
        await unitOfWork.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task The_copied_questions_of_the_next_version_keep_who_approved_them_and_when()
    {
        var store = new InMemoryCourseVersionStore();
        var approvedAt = Timestamp.From(new DateTimeOffset(2027, 2, 14, 16, 30, 0, TimeSpan.Zero));
        var source = PublishedWithQuestionsApprovedBy(Approver, approvedAt);
        store.Stored.Add(source);

        var drafted = await Handler(store, store).HandleAsync(
            new DraftNextVersion(source.Id, Editor),
            TestContext.Current.CancellationToken);

        (drafted is CourseVersionIdentifier).ShouldBeTrue();
        var next = store.Stored.Single(version => version.Id == drafted.ShouldSucceed());
        next.Questions.Count.ShouldBe(2);
        next.Questions.ShouldAllBe(question => question.Review == ReviewState.Approved);
        next.Questions.ShouldAllBe(question => question.ReviewedBy == Approver);
        next.Questions.ShouldAllBe(question => question.ReviewedAt == approvedAt);
    }

    /// <summary>
    /// The commit lost because another writer drafted the same next version first: looked up again after the lost
    /// commit, number 2 of the course now exists, so the answer names it rather than a change to the version.
    /// </summary>
    [Fact]
    public async Task A_next_version_whose_commit_lost_to_another_draft_of_the_same_number_is_told_the_next_version_exists()
    {
        var store = new InMemoryCourseVersionStore();
        var source = Published();
        store.Stored.Add(source);
        var concurrent = source.DraftNext(
            CourseVersionIdentifier.New(),
            Author,
            ChapterIdentifier.New,
            QuestionIdentifier.New,
            AnswerOptionIdentifier.New).ShouldSucceed();
        var lostRace = Substitute.For<IEditorialUnitOfWork>();
        lostRace.TryCommitAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            store.Stored.Add(concurrent);
            return LostRaces.VersionMovedOn();
        });

        var drafted = await Handler(store, lostRace).HandleAsync(
            new DraftNextVersion(source.Id, Editor),
            TestContext.Current.CancellationToken);

        (drafted is ApiError).ShouldBeTrue();
        drafted.ShouldBeRefused().Code.ShouldBe("editorial.next-version-exists");
        drafted.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.Conflict);
        drafted.ShouldBeRefused().Message.ShouldBe("The next version of this course already exists; continue that one instead of drafting another.");
    }

    private static DraftNextVersionHandler Handler(
        InMemoryCourseVersionStore store,
        IEditorialUnitOfWork unitOfWork) => new(store, store, unitOfWork);

    /// <summary>A published version of two questions, both approved by the given editor at the given time, submitted by the author and published by the reviewer.</summary>
    private static CourseVersion PublishedWithQuestionsApprovedBy(
        PersonIdentifier approver,
        Timestamp approvedAt)
    {
        var version = DraftWithChapter(out var chapter);
        (version.SetBlueprint(
            new TestBlueprint(QuestionCount.From(2), ScorePercent.From(80), RecurrenceInterval.Yearly),
            Author) is Unit).ShouldBeTrue();
        var first = version.AddQuestion(
            QuestionIdentifier.New(),
            SingleChoice(chapter),
            AnswerOptionIdentifier.New).ShouldSucceed();
        var second = version.AddQuestion(
            QuestionIdentifier.New(),
            SingleChoice(chapter),
            AnswerOptionIdentifier.New).ShouldSucceed();
        (version.ApproveQuestion(first, approver, ApproversName, approvedAt) is Unit).ShouldBeTrue();
        (version.ApproveQuestion(second, approver, ApproversName, approvedAt) is Unit).ShouldBeTrue();
        (version.Describe(CourseVersionBuilder.DefaultDescription) is Unit).ShouldBeTrue();
        (version.SubmitForReview(Author) is Unit).ShouldBeTrue();
        (version.Publish(Reviewer, ReviewPolicy.FourEyes, Now) is Unit).ShouldBeTrue();
        return version;
    }

    private static CourseVersion InState(string status)
    {
        switch (status)
        {
            case "Draft":
                return Draft();
            case "InReview":
                return InReview();
            case "Superseded":
                var superseded = Published();
                superseded.Supersede();
                superseded.Status.ShouldBe(CourseVersionStatus.Superseded);
                return superseded;
            default:
                throw new InvalidOperationException($"No version in state {status}.");
        }
    }
}

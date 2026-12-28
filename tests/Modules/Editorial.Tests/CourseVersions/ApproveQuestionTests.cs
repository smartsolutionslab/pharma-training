using System.Net;
using Microsoft.Extensions.Time.Testing;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.ApproveQuestion;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using static SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions.CourseVersionBuilder;
using static SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions.QuestionDrafts;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;

/// <summary>An editor signs a question off: who and when are recorded (story E7), and only a well-formed question can be.</summary>
public class ApproveQuestionTests
{
    private static readonly DateTimeOffset Start = new(2027, 3, 2, 14, 30, 0, TimeSpan.Zero);

    private readonly InMemoryCourseVersionStore store = new();
    private readonly FakeTimeProvider time = new(Start);

    [Fact]
    public async Task An_approved_question_of_a_draft_records_its_approver_and_the_time_once_committed()
    {
        var version = DraftWithQuestion(out _, out var id);
        store.Stored.Add(version);

        var approved = await Handler().HandleAsync(
            new ApproveQuestion(version.Id, id, Reviewer, ReviewersName),
            TestContext.Current.CancellationToken);

        (approved is Unit).ShouldBeTrue();
        var question = version.Questions.ShouldHaveSingleItem();
        question.Review.ShouldBe(ReviewState.Approved);
        question.ReviewedBy.ShouldBe(Reviewer);
        question.ReviewedAt.ShouldBe(Timestamp.From(Start));
        store.Commits.ShouldBe(1);
    }

    /// <summary>The name the command carries is the one recorded, in the same save as the approval (#205).</summary>
    [Fact]
    public async Task An_approved_question_records_the_reviewers_name_from_the_command_once_committed()
    {
        var version = DraftWithQuestion(out _, out var id);
        store.Stored.Add(version);

        var approved = await Handler().HandleAsync(
            new ApproveQuestion(version.Id, id, Reviewer, ReviewersName),
            TestContext.Current.CancellationToken);

        (approved is Unit).ShouldBeTrue();
        var question = version.Questions.ShouldHaveSingleItem();
        question.ReviewedBy.ShouldBe(Reviewer);
        question.ReviewedByName.ShouldBe(ReviewersName);
        question.ReviewedAt.ShouldBe(Timestamp.From(Start));
        store.Commits.ShouldBe(1);
    }

    /// <summary>The first approval stands: a second one is a conflict with the question's state, and nothing is saved.</summary>
    [Fact]
    public async Task Approving_an_approved_question_again_answers_conflict_and_the_first_approval_stands()
    {
        var version = DraftWithQuestion(out _, out var id);
        store.Stored.Add(version);
        ((await Handler().HandleAsync(
            new ApproveQuestion(version.Id, id, Author, AuthorsName),
            TestContext.Current.CancellationToken)) is Unit).ShouldBeTrue();
        time.Advance(TimeSpan.FromHours(3));

        var approved = await Handler().HandleAsync(
            new ApproveQuestion(version.Id, id, Reviewer, ReviewersName),
            TestContext.Current.CancellationToken);

        (approved is ApiError).ShouldBeTrue("an approved question was approved again");
        approved.ShouldBeRefused().Code.ShouldBe("editorial.question-already-approved");
        approved.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.Conflict);
        var question = version.Questions.ShouldHaveSingleItem();
        question.ReviewedBy.ShouldBe(Author);
        question.ReviewedAt.ShouldBe(Timestamp.From(Start));
        store.Commits.ShouldBe(1);
    }

    [Fact]
    public async Task A_question_of_a_version_in_review_can_be_approved()
    {
        var version = DraftWithQuestion(out _, out _);
        (version.SetBlueprint(
            new TestBlueprint(QuestionCount.From(1), ScorePercent.From(80), RecurrenceInterval.Yearly),
            Author) is Unit).ShouldBeTrue();
        (version.Describe(CourseVersionBuilder.DefaultDescription) is Unit).ShouldBeTrue();
        (version.SubmitForReview(Author) is Unit).ShouldBeTrue();
        var question = version.Questions.ShouldHaveSingleItem();
        store.Stored.Add(version);

        var approved = await Handler().HandleAsync(
            new ApproveQuestion(version.Id, question.Id, Reviewer, ReviewersName),
            TestContext.Current.CancellationToken);

        (approved is Unit).ShouldBeTrue();
        question.ReviewedBy.ShouldBe(Reviewer);
        question.ReviewedAt.ShouldBe(Timestamp.From(Start));
        store.Commits.ShouldBe(1);
    }

    [Fact]
    public async Task A_single_choice_question_with_two_correct_answers_cannot_be_processed()
    {
        var (version, id) = DraftHolding(TwoCorrectSingleChoice);

        var approved = await Handler().HandleAsync(
            new ApproveQuestion(version.Id, id, Reviewer, ReviewersName),
            TestContext.Current.CancellationToken);

        ShouldBeUnprocessable(approved.ShouldBeRefused(), "editorial.single-choice-one-correct", version);
    }

    [Fact]
    public async Task A_multiple_choice_question_without_a_correct_answer_cannot_be_processed()
    {
        var (version, id) = DraftHolding(NoCorrectMultipleChoice);

        var approved = await Handler().HandleAsync(
            new ApproveQuestion(version.Id, id, Reviewer, ReviewersName),
            TestContext.Current.CancellationToken);

        ShouldBeUnprocessable(approved.ShouldBeRefused(), "editorial.multiple-choice-a-correct", version);
    }

    [Fact]
    public async Task A_question_with_a_single_option_cannot_be_processed()
    {
        var (version, id) = DraftHolding(OneOption);

        var approved = await Handler().HandleAsync(
            new ApproveQuestion(version.Id, id, Reviewer, ReviewersName),
            TestContext.Current.CancellationToken);

        ShouldBeUnprocessable(approved.ShouldBeRefused(), "editorial.too-few-options", version);
    }

    [Fact]
    public async Task A_question_of_a_published_version_is_not_approved_again()
    {
        var version = Published();
        var question = version.Questions.ShouldHaveSingleItem();
        store.Stored.Add(version);

        var approved = await Handler().HandleAsync(
            new ApproveQuestion(version.Id, question.Id, Reviewer, ReviewersName),
            TestContext.Current.CancellationToken);

        approved.ShouldBeRefused().Code.ShouldBe("editorial.not-a-draft");
        approved.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.Conflict);
        question.ReviewedBy.ShouldBe(Author);
        store.Commits.ShouldBe(0);
    }

    [Fact]
    public async Task A_version_that_does_not_exist_is_not_found()
    {
        var approved = await Handler().HandleAsync(
            new ApproveQuestion(CourseVersionIdentifier.New(), QuestionIdentifier.New(), Reviewer, ReviewersName),
            TestContext.Current.CancellationToken);

        approved.ShouldBeRefused().Code.ShouldBe("editorial.course-version-not-found");
        approved.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.NotFound);
        store.Commits.ShouldBe(0);
    }

    [Fact]
    public async Task A_question_the_version_does_not_hold_is_not_found()
    {
        var version = DraftWithQuestion(out _, out _);
        store.Stored.Add(version);

        var approved = await Handler().HandleAsync(
            new ApproveQuestion(version.Id, QuestionIdentifier.New(), Reviewer, ReviewersName),
            TestContext.Current.CancellationToken);

        approved.ShouldBeRefused().Code.ShouldBe("editorial.question-not-found");
        approved.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.NotFound);
        store.Commits.ShouldBe(0);
    }

    private ApproveQuestionHandler Handler() => new(store, store, store, time);

    private (CourseVersion Version, QuestionIdentifier Question) DraftHolding(Func<ChapterIdentifier, DraftedQuestion> draft)
    {
        var version = DraftWithChapter(out var chapter);
        var question = version.AddQuestion(
            QuestionIdentifier.New(),
            draft(chapter),
            AnswerOptionIdentifier.New).ShouldSucceed();
        store.Stored.Add(version);
        return (version, question);
    }

    private void ShouldBeUnprocessable(
        ApiError error,
        string code,
        CourseVersion version)
    {
        error.Code.ShouldBe(code);
        error.Status.ShouldBe(HttpStatusCode.UnprocessableEntity);
        var question = version.Questions.ShouldHaveSingleItem();
        question.Review.ShouldBe(ReviewState.Unreviewed);
        question.ReviewedBy.ShouldBeNull();
        store.Commits.ShouldBe(0);
    }
}

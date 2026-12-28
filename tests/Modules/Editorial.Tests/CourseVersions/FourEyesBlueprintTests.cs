using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions.Events;
using static SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions.CourseVersionBuilder;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;

/// <summary>
/// The owner's decision of 2026-11-23 (#246): with four eyes on, the editor who last changed a version's test blueprint
/// does not publish it, as the submitter does not. <see cref="CourseVersion.BlueprintChangedBy"/> records that editor
/// on every change that takes effect once the version has had an approval (the issue's "changed after its last
/// approval"; orchestrator reading of 2026-11-24, after #364's review): a change before any approval records no one.
/// The last such change wins, a return and a
/// resubmission keep it, and the next version starts without one. The refusal is <see cref="FourEyesRequired"/>, checked
/// before <see cref="PublisherApprovedQuestions"/>. With four eyes off nothing changes.
/// </summary>
public class FourEyesBlueprintTests
{
    private const string FourEyes = "editorial.four-eyes";

    private static readonly Timestamp Later = Timestamp.From(new DateTimeOffset(2027, 3, 1, 10, 0, 0, TimeSpan.Zero));

    [Fact]
    public void With_four_eyes_on_the_editor_who_last_changed_the_test_blueprint_cannot_publish()
    {
        var version = InReviewWithBlueprintChangedBy(Reviewer);

        var published = version.Publish(Reviewer, ReviewPolicy.FourEyes, Now);

        (published is CourseVersionWorkflowError).ShouldBeTrue("the editor who last changed the test blueprint published the version under four eyes");
        published.ShouldBeRefused().Value.ShouldBeOfType<FourEyesRequired>().Code.ShouldBe(FourEyes);
        version.Status.ShouldBe(CourseVersionStatus.InReview);
        version.PublishedBy.ShouldBeNull();
        version.DomainEvents.OfType<CourseVersionPublished>().ShouldBeEmpty();
    }

    /// <summary>Both rules apply to an editor who changed the blueprint and approved: the four-eyes code wins, as for the submitter.</summary>
    [Fact]
    public void With_four_eyes_on_a_blueprint_changer_who_also_approved_is_refused_with_the_four_eyes_code()
    {
        var version = DraftWithChapter(out var chapter);
        var question = version.AddQuestion(
            QuestionIdentifier.New(),
            SingleChoice(chapter),
            AnswerOptionIdentifier.New).ShouldSucceed();
        (version.ApproveQuestion(question, Author, AuthorsName, Now) is Unit).ShouldBeTrue();
        (version.SetBlueprint(OneQuestion(80), Reviewer) is Unit).ShouldBeTrue();
        (version.ApproveQuestion(question, Reviewer, ReviewersName, Now) is Unit).ShouldBeTrue();
        (version.Describe(CourseVersionBuilder.DefaultDescription) is Unit).ShouldBeTrue();
        (version.SubmitForReview(Author) is Unit).ShouldBeTrue();

        var published = version.Publish(Reviewer, ReviewPolicy.FourEyes, Now);

        (published is CourseVersionWorkflowError).ShouldBeTrue();
        published.ShouldBeRefused().Value.ShouldBeOfType<FourEyesRequired>().Code.ShouldBe(FourEyes);
        version.Status.ShouldBe(CourseVersionStatus.InReview);
    }

    [Fact]
    public void With_four_eyes_on_an_editor_who_neither_submitted_approved_nor_changed_the_blueprint_publishes()
    {
        var version = InReviewWithBlueprintChangedBy(Reviewer);
        version.BlueprintChangedBy.ShouldBe(Reviewer);

        var published = version.Publish(Approver, ReviewPolicy.FourEyes, Now);

        (published is Unit).ShouldBeTrue();
        version.Status.ShouldBe(CourseVersionStatus.Published);
        version.PublishedBy.ShouldBe(Approver);
    }

    /// <summary>The approver changes the blueprint first, the reviewer last: only the reviewer is refused.</summary>
    [Fact]
    public void With_four_eyes_on_only_the_last_blueprint_changer_is_refused()
    {
        var version = DraftWithChapter(out var chapter);
        var question = version.AddQuestion(
            QuestionIdentifier.New(),
            SingleChoice(chapter),
            AnswerOptionIdentifier.New).ShouldSucceed();
        (version.ApproveQuestion(question, Author, AuthorsName, Now) is Unit).ShouldBeTrue();
        (version.SetBlueprint(OneQuestion(80), Approver) is Unit).ShouldBeTrue();
        (version.ApproveQuestion(question, Author, AuthorsName, Now) is Unit).ShouldBeTrue();
        (version.SetBlueprint(OneQuestion(81), Reviewer) is Unit).ShouldBeTrue();
        (version.ApproveQuestion(question, Author, AuthorsName, Now) is Unit).ShouldBeTrue();
        (version.Describe(CourseVersionBuilder.DefaultDescription) is Unit).ShouldBeTrue();
        (version.SubmitForReview(Author) is Unit).ShouldBeTrue();
        version.BlueprintChangedBy.ShouldBe(Reviewer);

        var byLastChanger = version.Publish(Reviewer, ReviewPolicy.FourEyes, Now);
        (byLastChanger is CourseVersionWorkflowError).ShouldBeTrue("the last blueprint changer published the version under four eyes");
        byLastChanger.ShouldBeRefused().Value.ShouldBeOfType<FourEyesRequired>();
        version.Status.ShouldBe(CourseVersionStatus.InReview);

        var byEarlierChanger = version.Publish(Approver, ReviewPolicy.FourEyes, Now);
        (byEarlierChanger is Unit).ShouldBeTrue();
        version.PublishedBy.ShouldBe(Approver);
    }

    [Fact]
    public void With_four_eyes_off_the_blueprint_changer_publishes()
    {
        var version = InReviewWithBlueprintChangedBy(Reviewer);
        version.BlueprintChangedBy.ShouldBe(Reviewer);

        var published = version.Publish(Reviewer, ReviewPolicy.SingleEditor, Now);

        (published is Unit).ShouldBeTrue();
        version.Status.ShouldBe(CourseVersionStatus.Published);
        version.PublishedBy.ShouldBe(Reviewer);
    }

    [Fact]
    public void Changing_the_blueprint_with_no_approval_to_reset_records_no_changer()
    {
        var version = DraftWithChapter(out var chapter);
        (version.AddQuestion(
            QuestionIdentifier.New(),
            SingleChoice(chapter),
            AnswerOptionIdentifier.New) is QuestionIdentifier).ShouldBeTrue();

        (version.SetBlueprint(OneQuestion(80), Reviewer) is Unit).ShouldBeTrue();

        version.BlueprintChangedBy.ShouldBeNull();
    }

    [Fact]
    public void Saving_the_same_blueprint_again_records_no_changer()
    {
        var version = DraftWithChapter(out var chapter);
        var question = version.AddQuestion(
            QuestionIdentifier.New(),
            SingleChoice(chapter),
            AnswerOptionIdentifier.New).ShouldSucceed();
        (version.ApproveQuestion(question, Author, AuthorsName, Now) is Unit).ShouldBeTrue();

        (version.SetBlueprint(TestBlueprint.Default, Reviewer) is Unit).ShouldBeTrue();
        version.BlueprintChangedBy.ShouldBeNull();

        (version.SetBlueprint(OneQuestion(80), Approver) is Unit).ShouldBeTrue();
        (version.ApproveQuestion(question, Author, AuthorsName, Now) is Unit).ShouldBeTrue();
        (version.SetBlueprint(OneQuestion(80), Reviewer) is Unit).ShouldBeTrue();
        version.BlueprintChangedBy.ShouldBe(Approver);
    }

    [Fact]
    public void A_refused_blueprint_change_records_no_changer()
    {
        var version = InReviewWithBlueprintChangedBy(Approver);

        var refused = version.SetBlueprint(OneQuestion(90), Reviewer);

        (refused is DomainError).ShouldBeTrue();
        refused.ShouldBeRefused().ShouldBeOfType<NotADraft>();
        version.BlueprintChangedBy.ShouldBe(Approver);
    }

    [Fact]
    public void The_blueprint_changer_is_kept_across_a_return_and_a_resubmission()
    {
        var version = InReviewWithBlueprintChangedBy(Reviewer);
        (version.ReturnToDraft(
            Approver,
            ApproversName,
            ReturnReason.From("Kapitel 1 braucht eine Quelle."),
            Now) is CourseVersionReturn).ShouldBeTrue();
        version.BlueprintChangedBy.ShouldBe(Reviewer);
        (version.Describe(CourseVersionBuilder.DefaultDescription) is Unit).ShouldBeTrue();
        (version.SubmitForReview(Author) is Unit).ShouldBeTrue();
        version.BlueprintChangedBy.ShouldBe(Reviewer);

        var published = version.Publish(Reviewer, ReviewPolicy.FourEyes, Now);

        (published is CourseVersionWorkflowError).ShouldBeTrue("a return and a resubmission let the blueprint changer publish under four eyes");
        published.ShouldBeRefused().Value.ShouldBeOfType<FourEyesRequired>();
        version.Status.ShouldBe(CourseVersionStatus.InReview);
    }

    [Fact]
    public void The_next_version_starts_without_a_blueprint_changer()
    {
        var published = InReviewWithBlueprintChangedBy(Reviewer);
        (published.Publish(Approver, ReviewPolicy.FourEyes, Now) is Unit).ShouldBeTrue();
        published.BlueprintChangedBy.ShouldBe(Reviewer);

        var next = published.DraftNext(
            CourseVersionIdentifier.New(),
            Author,
            ChapterIdentifier.New,
            QuestionIdentifier.New,
            AnswerOptionIdentifier.New).ShouldSucceed();

        next.BlueprintChangedBy.ShouldBeNull();
    }

    /// <summary>Bypass (a) of #364's review: a second change while nothing is approved still names its editor.</summary>
    [Fact]
    public void A_second_change_while_nothing_is_approved_records_its_editor_and_bars_them()
    {
        var version = DraftWithChapter(out var chapter);
        var question = version.AddQuestion(
            QuestionIdentifier.New(),
            SingleChoice(chapter),
            AnswerOptionIdentifier.New).ShouldSucceed();
        (version.ApproveQuestion(question, Author, AuthorsName, Now) is Unit).ShouldBeTrue();
        (version.SetBlueprint(OneQuestion(80), Approver) is Unit).ShouldBeTrue();
        (version.SetBlueprint(OneQuestion(90), Reviewer) is Unit).ShouldBeTrue();
        version.BlueprintChangedBy.ShouldBe(Reviewer);
        (version.ApproveQuestion(question, Author, AuthorsName, Now) is Unit).ShouldBeTrue();
        (version.Describe(CourseVersionBuilder.DefaultDescription) is Unit).ShouldBeTrue();
        (version.SubmitForReview(Author) is Unit).ShouldBeTrue();

        var published = version.Publish(Reviewer, ReviewPolicy.FourEyes, Now);

        (published is CourseVersionWorkflowError).ShouldBeTrue("the editor who last changed the settings published under four eyes");
        published.ShouldBeRefused().Value.ShouldBeOfType<FourEyesRequired>();
    }

    /// <summary>Bypass (b) of #364's review: an edit that clears the approval first does not hide the next change.</summary>
    [Fact]
    public void A_change_after_an_edit_cleared_the_approvals_records_its_editor_and_bars_them()
    {
        var version = DraftWithChapter(out var chapter);
        var question = version.AddQuestion(
            QuestionIdentifier.New(),
            SingleChoice(chapter),
            AnswerOptionIdentifier.New).ShouldSucceed();
        (version.ApproveQuestion(question, Author, AuthorsName, Now) is Unit).ShouldBeTrue();
        (version.EditQuestion(
            question,
            SingleChoice(chapter),
            Reviewer,
            AnswerOptionIdentifier.New) is Unit).ShouldBeTrue();
        version.Questions.ShouldHaveSingleItem().Review.ShouldBe(ReviewState.Unreviewed);
        (version.SetBlueprint(OneQuestion(80), Reviewer) is Unit).ShouldBeTrue();
        version.BlueprintChangedBy.ShouldBe(Reviewer);
        (version.ApproveQuestion(question, Author, AuthorsName, Now) is Unit).ShouldBeTrue();
        (version.Describe(CourseVersionBuilder.DefaultDescription) is Unit).ShouldBeTrue();
        (version.SubmitForReview(Author) is Unit).ShouldBeTrue();

        var published = version.Publish(Reviewer, ReviewPolicy.FourEyes, Now);

        (published is CourseVersionWorkflowError).ShouldBeTrue("the editor who changed the settings after clearing the approval published under four eyes");
        published.ShouldBeRefused().Value.ShouldBeOfType<FourEyesRequired>();
    }

    [Fact]
    public void A_change_after_a_chapter_replacement_cleared_the_approvals_records_its_editor()
    {
        var version = DraftWithChapter(out var chapter);
        var question = version.AddQuestion(
            QuestionIdentifier.New(),
            SingleChoice(chapter),
            AnswerOptionIdentifier.New).ShouldSucceed();
        (version.ApproveQuestion(question, Author, AuthorsName, Now) is Unit).ShouldBeTrue();
        (version.ReplaceChapter(
            TextChapter(chapter, "Händehygiene", "Neu: vor und nach …"),
            Reviewer) is Unit).ShouldBeTrue();

        (version.SetBlueprint(OneQuestion(80), Reviewer) is Unit).ShouldBeTrue();

        version.BlueprintChangedBy.ShouldBe(Reviewer);
    }

    [Fact]
    public void The_first_approval_is_remembered_and_later_approvals_keep_it()
    {
        var version = DraftWithChapter(out var chapter);
        version.FirstApprovedAt.ShouldBeNull();
        var first = version.AddQuestion(
            QuestionIdentifier.New(),
            SingleChoice(chapter),
            AnswerOptionIdentifier.New).ShouldSucceed();
        var second = version.AddQuestion(
            QuestionIdentifier.New(),
            SingleChoice(chapter),
            AnswerOptionIdentifier.New).ShouldSucceed();

        (version.ApproveQuestion(first, Author, AuthorsName, Now) is Unit).ShouldBeTrue();
        (version.ApproveQuestion(second, Author, AuthorsName, Later) is Unit).ShouldBeTrue();

        version.FirstApprovedAt.ShouldBe(Now);
    }

    [Fact]
    public void A_next_version_with_copied_approvals_has_been_approved_so_a_change_after_an_edit_records_its_editor()
    {
        var published = Published(out _);
        var next = published.DraftNext(
            CourseVersionIdentifier.New(),
            Author,
            ChapterIdentifier.New,
            QuestionIdentifier.New,
            AnswerOptionIdentifier.New).ShouldSucceed();
        next.FirstApprovedAt.ShouldNotBeNull();
        var question = next.Questions.ShouldHaveSingleItem();
        (next.EditQuestion(
            question.Id,
            SingleChoice(question.Chapter),
            Reviewer,
            AnswerOptionIdentifier.New) is Unit).ShouldBeTrue();

        (next.SetBlueprint(OneQuestion(90), Reviewer) is Unit).ShouldBeTrue();

        next.BlueprintChangedBy.ShouldBe(Reviewer);
    }

    /// <summary>
    /// A version of one question whose blueprint the given editor changed after the author had approved the question,
    /// which reset that approval; the author approved it again and submitted the version.
    /// </summary>
    private static CourseVersion InReviewWithBlueprintChangedBy(PersonIdentifier changer)
    {
        var version = DraftWithChapter(out var chapter);
        var question = version.AddQuestion(
            QuestionIdentifier.New(),
            SingleChoice(chapter),
            AnswerOptionIdentifier.New).ShouldSucceed();
        (version.ApproveQuestion(question, Author, AuthorsName, Now) is Unit).ShouldBeTrue();
        (version.SetBlueprint(OneQuestion(80), changer) is Unit).ShouldBeTrue();
        (version.ApproveQuestion(question, Author, AuthorsName, Now) is Unit).ShouldBeTrue();
        (version.Describe(CourseVersionBuilder.DefaultDescription) is Unit).ShouldBeTrue();
        (version.SubmitForReview(Author) is Unit).ShouldBeTrue();
        return version;
    }

    private static TestBlueprint OneQuestion(int passingScore) =>
        new(QuestionCount.From(1), ScorePercent.From(passingScore), RecurrenceInterval.Yearly);
}

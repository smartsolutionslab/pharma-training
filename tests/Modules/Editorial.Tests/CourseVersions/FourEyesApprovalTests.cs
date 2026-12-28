using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using static SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions.CourseVersionBuilder;
using static SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions.QuestionDrafts;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;

/// <summary>
/// Which approvals count for four eyes (ADR 0007, the owner's decision of 2026-11-22): a question copied by
/// <see cref="CourseVersion.DraftNext"/> keeps its approver, who then cannot publish the next version; an approval an
/// edit or a change of the test's settings took away no longer bars the editor who gave it. Refusals are read through <see cref="CourseVersionFailures.From(DomainError)"/>
/// so the tests hold whichever error type the workflow returns.
/// </summary>
public class FourEyesApprovalTests
{
    private const string PublisherApprovedQuestions = "editorial.publisher-approved-questions";

    [Fact]
    public void With_four_eyes_on_the_approver_of_a_copied_question_cannot_publish_the_next_version()
    {
        var next = NextOf(PublishedApprovedBy(Approver));
        next.Questions.ShouldHaveSingleItem().ReviewedBy.ShouldBe(Approver);
        (next.Describe(CourseVersionBuilder.DefaultDescription) is Unit).ShouldBeTrue();
        (next.SubmitForReview(Author) is Unit).ShouldBeTrue();

        var published = next.Publish(Approver, ReviewPolicy.FourEyes, Now);

        (published is CourseVersionWorkflowError).ShouldBeTrue("the approver of a copied question published the next version under four eyes");
        CourseVersionFailures.From(published.ShouldBeRefused()).Code.ShouldBe(PublisherApprovedQuestions);
        next.Status.ShouldBe(CourseVersionStatus.InReview);
        next.PublishedBy.ShouldBeNull();
    }

    [Fact]
    public void With_four_eyes_off_the_approver_of_a_copied_question_publishes_the_next_version()
    {
        var next = NextOf(PublishedApprovedBy(Approver));
        (next.Describe(CourseVersionBuilder.DefaultDescription) is Unit).ShouldBeTrue();
        (next.SubmitForReview(Author) is Unit).ShouldBeTrue();

        var published = next.Publish(Approver, ReviewPolicy.SingleEditor, Now);

        (published is Unit).ShouldBeTrue();
        next.PublishedBy.ShouldBe(Approver);
    }

    [Fact]
    public void With_four_eyes_on_an_editor_whose_approval_an_edit_took_away_publishes()
    {
        var version = DraftWithQuestion(out var chapter, out var id);
        (version.SetBlueprint(
            new TestBlueprint(QuestionCount.From(1), ScorePercent.From(80), RecurrenceInterval.Yearly),
            Author) is Unit).ShouldBeTrue();
        (version.ApproveQuestion(id, Approver, ApproversName, Now) is Unit).ShouldBeTrue();
        (version.EditQuestion(id, MultipleChoice(chapter), Author, AnswerOptionIdentifier.New) is Unit).ShouldBeTrue();
        (version.ApproveQuestion(id, Author, AuthorsName, Now) is Unit).ShouldBeTrue();
        (version.Describe(CourseVersionBuilder.DefaultDescription) is Unit).ShouldBeTrue();
        (version.SubmitForReview(Author) is Unit).ShouldBeTrue();

        var published = version.Publish(Approver, ReviewPolicy.FourEyes, Now);

        (published is Unit).ShouldBeTrue();
        version.Status.ShouldBe(CourseVersionStatus.Published);
        version.PublishedBy.ShouldBe(Approver);
    }

    [Fact]
    public void With_four_eyes_on_the_approver_of_a_copied_question_that_was_edited_and_approved_again_publishes_the_next_version()
    {
        var next = NextOf(PublishedApprovedBy(Approver));
        var copied = next.Questions.ShouldHaveSingleItem();
        (next.EditQuestion(
            copied.Id,
            MultipleChoice(copied.Chapter),
            Author,
            AnswerOptionIdentifier.New) is Unit).ShouldBeTrue();
        (next.ApproveQuestion(copied.Id, Author, AuthorsName, Now) is Unit).ShouldBeTrue();
        (next.Describe(CourseVersionBuilder.DefaultDescription) is Unit).ShouldBeTrue();
        (next.SubmitForReview(Author) is Unit).ShouldBeTrue();

        var published = next.Publish(Approver, ReviewPolicy.FourEyes, Now);

        (published is Unit).ShouldBeTrue();
        next.PublishedBy.ShouldBe(Approver);
    }

    [Fact]
    public void With_four_eyes_on_the_approver_of_a_copied_question_whose_approval_a_blueprint_change_took_away_publishes_the_next_version()
    {
        var next = NextOf(PublishedApprovedBy(Approver));
        var copied = next.Questions.ShouldHaveSingleItem();
        (next.SetBlueprint(
            new TestBlueprint(QuestionCount.From(1), ScorePercent.From(81), RecurrenceInterval.Yearly),
            Author) is Unit).ShouldBeTrue();
        (next.ApproveQuestion(copied.Id, Author, AuthorsName, Now) is Unit).ShouldBeTrue();
        (next.Describe(CourseVersionBuilder.DefaultDescription) is Unit).ShouldBeTrue();
        (next.SubmitForReview(Author) is Unit).ShouldBeTrue();

        var published = next.Publish(Approver, ReviewPolicy.FourEyes, Now);

        (published is Unit).ShouldBeTrue();
        next.PublishedBy.ShouldBe(Approver);
    }

    /// <summary>A first version of one question approved by <paramref name="approver"/>, submitted by the author, published by the reviewer.</summary>
    private static CourseVersion PublishedApprovedBy(PersonIdentifier approver)
    {
        var version = DraftWithQuestion(out _, out var id);
        (version.SetBlueprint(
            new TestBlueprint(QuestionCount.From(1), ScorePercent.From(80), RecurrenceInterval.Yearly),
            Author) is Unit).ShouldBeTrue();
        (version.ApproveQuestion(id, approver, ApproversName, Now) is Unit).ShouldBeTrue();
        (version.Describe(CourseVersionBuilder.DefaultDescription) is Unit).ShouldBeTrue();
        (version.SubmitForReview(Author) is Unit).ShouldBeTrue();
        (version.Publish(Reviewer, ReviewPolicy.FourEyes, Now) is Unit).ShouldBeTrue();
        return version;
    }

    private static CourseVersion NextOf(CourseVersion published) =>
        published.DraftNext(
            CourseVersionIdentifier.New(),
            Author,
            ChapterIdentifier.New,
            QuestionIdentifier.New,
            AnswerOptionIdentifier.New).ShouldSucceed();
}

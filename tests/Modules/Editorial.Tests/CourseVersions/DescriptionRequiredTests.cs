using System.Net;
using System.Reflection;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions.Events;
using static SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions.CourseVersionBuilder;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;

/// <summary>
/// #503: a course needs a description before it is submitted for review, and again before it is published, since a
/// version loaded in review may hold rows its rules never took (one already in review when the rule shipped). The
/// thumbnail stays optional. The refusal is the workflow error <see cref="DescriptionMissing"/>, 409
/// <c>editorial.description-missing</c>.
/// </summary>
public class DescriptionRequiredTests
{
    private static readonly CourseDescription Teaser = CourseDescription.From("Was die Apotheke täglich für saubere Hände tut.");

    [Fact]
    public void A_draft_without_a_description_is_not_submitted()
    {
        var version = UndescribedReadyToSubmit();

        var submitted = version.SubmitForReview(Author);

        (submitted is CourseVersionWorkflowError).ShouldBeTrue("a draft without a description was submitted");
        CourseVersionFailures.From(submitted.ShouldBeRefused()).Code.ShouldBe("editorial.description-missing");
        version.Status.ShouldBe(CourseVersionStatus.Draft);
        version.SubmittedBy.ShouldBeNull();
        version.DomainEvents.OfType<SubmittedForReview>().ShouldBeEmpty();
    }

    [Fact]
    public void A_draft_with_a_description_and_no_thumbnail_is_submitted()
    {
        var version = UndescribedReadyToSubmit();
        (version.Describe(Teaser) is Unit).ShouldBeTrue();

        var submitted = version.SubmitForReview(Author);

        (submitted is Unit).ShouldBeTrue();
        version.Status.ShouldBe(CourseVersionStatus.InReview);
    }

    /// <summary>The description is checked after the chapters: a draft with neither is told it needs a chapter first.</summary>
    [Fact]
    public void A_draft_without_chapters_or_a_description_is_told_it_needs_a_chapter()
    {
        var version = Draft();

        var submitted = version.SubmitForReview(Author);

        CourseVersionFailures.From(submitted.ShouldBeRefused()).Code.ShouldBe("editorial.no-chapters");
    }

    /// <summary>The description is checked after the status: a draft without one is told it is not in review.</summary>
    [Fact]
    public void Publishing_an_undescribed_draft_is_told_it_is_not_in_review()
    {
        var version = UndescribedReadyToSubmit();

        var published = version.Publish(Reviewer, ReviewPolicy.FourEyes, Now);

        CourseVersionFailures.From(published.ShouldBeRefused()).Code.ShouldBe("editorial.not-in-review");
    }

    [Theory]
    [InlineData(ReviewPolicy.SingleEditor)]
    [InlineData(ReviewPolicy.FourEyes)]
    public void A_version_loaded_in_review_without_a_description_is_not_published(ReviewPolicy policy)
    {
        var version = UndescribedReadyToSubmit();
        (version.Describe(Teaser) is Unit).ShouldBeTrue();
        (version.SubmitForReview(Author) is Unit).ShouldBeTrue();

        // A row the rules would refuse, loaded by EF Core past them: a version submitted before #503 has no description.
        LoadWithoutDescription(version);

        var published = Should.NotThrow(() => version.Publish(Reviewer, policy, Now));

        (published is CourseVersionWorkflowError).ShouldBeTrue("a version in review without a description was published");
        CourseVersionFailures.From(published.ShouldBeRefused()).Code.ShouldBe("editorial.description-missing");
        version.Status.ShouldBe(CourseVersionStatus.InReview);
        version.PublishedBy.ShouldBeNull();
        version.DomainEvents.OfType<CourseVersionPublished>().ShouldBeEmpty();
    }

    [Fact]
    public void A_version_in_review_with_a_description_is_published()
    {
        var version = UndescribedReadyToSubmit();
        (version.Describe(Teaser) is Unit).ShouldBeTrue();
        (version.SubmitForReview(Author) is Unit).ShouldBeTrue();

        (version.Publish(Reviewer, ReviewPolicy.FourEyes, Now) is Unit).ShouldBeTrue();

        version.Status.ShouldBe(CourseVersionStatus.Published);
    }

    [Fact]
    public void The_next_version_of_a_described_one_is_submitted_without_describing_it_again()
    {
        var published = UndescribedReadyToSubmit();
        (published.Describe(Teaser) is Unit).ShouldBeTrue();
        (published.SubmitForReview(Author) is Unit).ShouldBeTrue();
        (published.Publish(Reviewer, ReviewPolicy.FourEyes, Now) is Unit).ShouldBeTrue();
        var next = published.DraftNext(
            CourseVersionIdentifier.New(),
            Author,
            ChapterIdentifier.New,
            QuestionIdentifier.New,
            AnswerOptionIdentifier.New).ShouldSucceed();

        var submitted = next.SubmitForReview(Author);

        (submitted is Unit).ShouldBeTrue();
        next.Status.ShouldBe(CourseVersionStatus.InReview);
    }

    [Fact]
    public void A_missing_description_is_a_conflict_with_its_own_code_and_message()
    {
        var error = CourseVersionFailures.From(CourseVersionErrors.Workflow.DescriptionMissing(CourseVersionIdentifier.New()));

        error.Code.ShouldBe("editorial.description-missing");
        error.Message.ShouldBe("A course needs a description before it is submitted or published.");
        error.Status.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public void A_missing_description_maps_to_the_same_code_and_status_as_a_domain_error()
    {
        DomainError error = new DescriptionMissing(CourseVersionIdentifier.New());

        var mapped = CourseVersionFailures.From(error);

        mapped.Code.ShouldBe("editorial.description-missing");
        mapped.Status.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public void A_missing_description_is_a_workflow_error()
    {
        CourseVersionWorkflowError error = new DescriptionMissing(CourseVersionIdentifier.New());

        error.Value.ShouldBeOfType<DescriptionMissing>().Code.ShouldBe("editorial.description-missing");
    }

    /// <summary>
    /// A draft with one chapter and one approved question, as many as its blueprint asks, and no description, built here
    /// rather than with <see cref="CourseVersionBuilder.ReadyToSubmit(string)"/>, which describes its drafts.
    /// </summary>
    private static CourseVersion UndescribedReadyToSubmit()
    {
        var version = DraftWithChapter(out var chapter);
        (version.SetBlueprint(
            new TestBlueprint(QuestionCount.From(1), ScorePercent.From(80), RecurrenceInterval.Yearly),
            Author) is Unit).ShouldBeTrue();
        var question = version.AddQuestion(
            QuestionIdentifier.New(),
            SingleChoice(chapter),
            AnswerOptionIdentifier.New).ShouldSucceed();
        (version.ApproveQuestion(question, Author, AuthorsName, Now) is Unit).ShouldBeTrue();
        version.Description.ShouldBeNull();
        return version;
    }

    /// <summary>Stands in for EF Core loading a row whose description column is null, past the aggregate's rules.</summary>
    private static void LoadWithoutDescription(CourseVersion version)
    {
        var description = typeof(CourseVersion).GetProperty(
            nameof(CourseVersion.Description),
            BindingFlags.Public | BindingFlags.Instance).ShouldNotBeNull();
        description.SetValue(version, null);
        version.Description.ShouldBeNull();
    }
}

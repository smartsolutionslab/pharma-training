using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using static SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions.CourseVersionBuilder;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;

/// <summary>
/// #503: a draft's description is set with <see cref="CourseVersion.Describe"/>, like all content only while the version is
/// a draft, and the next version starts with the description of the one it is drafted from.
/// </summary>
public class CourseVersionDescriptionTests
{
    private static readonly CourseDescription Teaser = CourseDescription.From("Was die Apotheke täglich für saubere Hände tut.");

    public static TheoryData<string> NotDrafts { get; } = ["in review", "published", "superseded", "retired"];

    [Fact]
    public void A_first_draft_has_no_description()
    {
        Draft().Description.ShouldBeNull();
    }

    [Fact]
    public void Describing_a_draft_sets_its_description()
    {
        var version = Draft();

        var described = version.Describe(Teaser);

        (described is Unit).ShouldBeTrue();
        version.Description.ShouldBe(Teaser);
    }

    [Fact]
    public void Describing_a_draft_again_replaces_its_description()
    {
        var version = Draft();
        (version.Describe(Teaser) is Unit).ShouldBeTrue();
        var replacement = CourseDescription.From("Händehygiene, kurz erklärt.");

        (version.Describe(replacement) is Unit).ShouldBeTrue();

        version.Description.ShouldBe(replacement);
    }

    /// <summary>The description is no test content: it sends no question back to review and records nobody for four eyes.</summary>
    [Fact]
    public void Describing_a_draft_keeps_its_approvals_and_records_no_editor()
    {
        var version = ReadyToSubmit();
        var blueprintChangedBy = version.BlueprintChangedBy;

        (version.Describe(Teaser) is Unit).ShouldBeTrue();

        version.Questions.ShouldAllBe(question => question.Review == ReviewState.Approved);
        version.BlueprintChangedBy.ShouldBe(blueprintChangedBy);
    }

    [Theory]
    [MemberData(nameof(NotDrafts))]
    public void A_version_that_is_no_draft_keeps_its_description(string state)
    {
        var version = InState(state);
        var before = version.Description;

        var described = version.Describe(CourseDescription.From("Eine neue Beschreibung."));

        (described is DomainError).ShouldBeTrue();
        described.ShouldBeRefused().ShouldBeOfType<NotADraft>();
        described.ShouldBeRefused().Code.ShouldBe("editorial.not-a-draft");
        version.Description.ShouldBe(before);
    }

    [Fact]
    public void The_next_version_starts_with_the_description_of_the_published_one()
    {
        var published = ReadyToSubmit();
        (published.Describe(Teaser) is Unit).ShouldBeTrue();
        (published.SubmitForReview(Author) is Unit).ShouldBeTrue();
        (published.Publish(Reviewer, ReviewPolicy.FourEyes, Now) is Unit).ShouldBeTrue();

        var next = published.DraftNext(
            CourseVersionIdentifier.New(),
            Author,
            ChapterIdentifier.New,
            QuestionIdentifier.New,
            AnswerOptionIdentifier.New).ShouldSucceed();

        next.Description.ShouldBe(Teaser);
    }

    private static CourseVersion InState(string state)
    {
        switch (state)
        {
            case "in review":
                return InReview();
            case "published":
                return Published();
            case "superseded":
                var superseded = Published();
                superseded.Supersede();
                superseded.Status.ShouldBe(CourseVersionStatus.Superseded);
                return superseded;
            case "retired":
                var retired = Published();
                (retired.Retire(Author, Now) is Unit).ShouldBeTrue();
                return retired;
            default:
                throw new InvalidOperationException($"No version in the state '{state}'.");
        }
    }
}

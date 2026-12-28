using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Assignments;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Tests.Domain;

public sealed class AssignmentValueObjectTests
{
    [Fact]
    public void An_empty_identity_is_refused()
    {
        Should.Throw<GuardException>(() => PharmacyIdentifier.From(Guid.Empty));
        Should.Throw<GuardException>(() => PersonIdentifier.From(Guid.Empty));
        Should.Throw<GuardException>(() => CourseIdentifier.From(Guid.Empty));
    }

    [Fact]
    public void A_missing_text_is_refused()
    {
        Should.Throw<GuardException>(() => CourseTitle.From(null!));
        Should.Throw<GuardException>(() => LearnerName.From(null!));
        Should.Throw<GuardException>(() => RefusalCode.From(null!));
    }

    [Theory]
    [InlineData("", false)]
    [InlineData(" \t ", false)]
    [InlineData("Hygiene", true)]
    public void A_blank_title_or_name_names_nothing(
        string text,
        bool canName)
    {
        CourseTitle.From(text).CanName.ShouldBe(canName);
        LearnerName.From(text).CanName.ShouldBe(canName);
    }

    [Theory]
    [InlineData(200, true)]
    [InlineData(201, false)]
    public void A_title_or_name_is_at_most_200_characters_long_once_trimmed(
        int length,
        bool canName)
    {
        var text = $"  {new string('a', length)}  ";

        CourseTitle.From(text).CanName.ShouldBe(canName);
        LearnerName.From(text).CanName.ShouldBe(canName);
    }

    [Theory]
    [InlineData("Mu\u0308ller  Anna ", " m\u00fcller anna", true)]
    [InlineData("Anna Schmidt", "Anna", false)]
    [InlineData("Anna \ud800", "anna  \ud800", true)]
    [InlineData("Anna \ud800", "Anna \ufffd", false)]
    public void A_title_or_name_matches_after_trimming_whitespace_normalisation_and_case_but_never_in_part(
        string one,
        string other,
        bool same)
    {
        CourseTitle.From(one).IsSameTitleAs(CourseTitle.From(other)).ShouldBe(same);
        LearnerName.SameName.Equals(LearnerName.From(one), LearnerName.From(other)).ShouldBe(same);
        new[] { LearnerName.From(one), LearnerName.From(other) }.Distinct(LearnerName.SameName).Count()
            .ShouldBe(same ? 1 : 2);
    }

    [Fact]
    public void No_name_is_the_same_as_no_name_only()
    {
        LearnerName.SameName.Equals(null, null).ShouldBeTrue();
        LearnerName.SameName.Equals(LearnerName.From("Anna"), null).ShouldBeFalse();
        LearnerName.SameName.Equals(null, LearnerName.From("Anna")).ShouldBeFalse();
    }

    [Fact]
    public void Every_value_reads_as_the_plain_value_it_holds()
    {
        var id = Guid.CreateVersion7();

        PharmacyIdentifier.From(id).ToString().ShouldBe(id.ToString());
        PersonIdentifier.From(id).ToString().ShouldBe(id.ToString());
        CourseIdentifier.From(id).ToString().ShouldBe(id.ToString());
        CourseTitle.From("Hygiene").ToString().ShouldBe("Hygiene");
        LearnerName.From("Anna Schmidt").ToString().ShouldBe("Anna Schmidt");
        RefusalCode.From("compliance.learner-inactive").ToString().ShouldBe("compliance.learner-inactive");
        DueDate.From(new DateOnly(2027, 1, 31)).ToString().ShouldBe("2027-01-31");
        RecurrenceInterval.From(12).ToString().ShouldBe("12");
    }
}

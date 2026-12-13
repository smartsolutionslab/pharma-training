using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Courses;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Tests.Courses;

/// <summary>#698: how long a completion stays valid is the course's rule, not the matrix's.</summary>
public class CourseValidityTests
{
    private readonly CourseId course = CourseId.From(Guid.CreateVersion7());

    [Theory]
    [InlineData("2027-03-01T10:00:00+01:00", 24, "2029-03-01")]
    [InlineData("2027-01-31T10:00:00+01:00", 1, "2027-02-28")]
    [InlineData("2027-03-01T23:30:00+00:00", 12, "2028-03-02")]
    public void A_completion_is_valid_until_its_day_in_germany_that_many_months_on(
        string completedAt,
        int months,
        string validUntil)
    {
        var until = ValidityMonths.From(months).ValidUntil(Timestamp.From(DateTimeOffset.Parse(
            completedAt,
            System.Globalization.CultureInfo.InvariantCulture)));

        until.ShouldBe(CalendarDate.From(DateOnly.Parse(
            validUntil,
            System.Globalization.CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void A_completion_certified_on_an_older_version_keeps_that_versions_validity()
    {
        var first = Version(1, 12);
        var second = Version(2, 36);
        var published = PublishedCourse.Of(course, [first, second], []).Value;

        published.ValidityOf(Option<CourseVersionId>.Some(first.Id)).ShouldBe(ValidityMonths.From(12));
    }

    [Fact]
    public void Without_a_certified_version_the_latest_versions_validity_counts()
    {
        var published = PublishedCourse.Of(course, [Version(1, 12), Version(2, 36)], []).Value;

        published.ValidityOf(Option<CourseVersionId>.None).ShouldBe(ValidityMonths.From(36));
    }

    [Fact]
    public void A_certified_version_that_has_not_arrived_counts_the_latest_versions_validity()
    {
        var published = PublishedCourse.Of(course, [Version(1, 12)], []).Value;

        published.ValidityOf(Option<CourseVersionId>.Some(CourseVersionId.From(Guid.CreateVersion7())))
            .ShouldBe(ValidityMonths.From(12));
    }

    private CourseVersion Version(
        int number,
        int months) =>
        CourseVersion.Published(
            CourseVersionId.From(Guid.CreateVersion7()),
            course,
            VersionNumber.From(number),
            CourseTitle.From("Kühlkette"),
            ValidityMonths.From(months));
}

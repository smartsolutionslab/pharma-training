using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Courses;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Tests.Courses;

public class PublishedCourseTests
{
    private readonly CourseIdentifier course = CourseIdentifier.From(Guid.CreateVersion7());

    [Fact]
    public void A_course_none_of_whose_versions_has_arrived_is_no_published_course() =>
        PublishedCourse.Of(course, [], []).ShouldBeNull();

    [Fact]
    public void A_course_with_only_a_retirement_and_no_version_is_no_published_course() =>
        PublishedCourse.Of(
            course,
            [],
            [Retirement(CourseVersionIdentifier.From(Guid.CreateVersion7()))]).ShouldBeNull();

    [Fact]
    public void A_course_with_one_version_has_it_as_its_latest_and_current_version()
    {
        var first = Version(1, "Kühlkette");

        var published = PublishedCourse.Of(course, [first], []).ShouldNotBeNull();

        published.Course.ShouldBe(course);
        published.Latest.ShouldBeSameAs(first);
        published.Title.ShouldBe(CourseTitle.From("Kühlkette"));
        published.State.ShouldBe(PublishedCourseState.Available);
        published.CurrentVersion().ShouldNotBeNull().ShouldBeSameAs(first);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_current_version_is_the_highest_number_whatever_order_the_versions_arrived_in(bool newerFirst)
    {
        var older = Version(1, "Kühlkette 1");
        var newer = Version(2, "Kühlkette 2");
        IReadOnlyCollection<CourseVersion> arrived = newerFirst ? [newer, older] : [older, newer];

        var published = PublishedCourse.Of(course, arrived, []).ShouldNotBeNull();

        published.Latest.ShouldBeSameAs(newer);
        published.Title.ShouldBe(CourseTitle.From("Kühlkette 2"));
        published.State.ShouldBe(PublishedCourseState.Available);
        published.CurrentVersion().ShouldNotBeNull().ShouldBeSameAs(newer);
    }

    [Fact]
    public void A_course_whose_highest_version_is_retired_has_no_current_version_but_keeps_that_versions_title()
    {
        var older = Version(1, "Kühlkette 1");
        var newer = Version(2, "Kühlkette 2");

        var published = PublishedCourse.Of(course, [older, newer], [Retirement(newer.Id)]).ShouldNotBeNull();

        published.State.ShouldBe(PublishedCourseState.Retired);
        published.CurrentVersion().ShouldBeNull();
        published.Latest.ShouldBeSameAs(newer);
        published.Title.ShouldBe(CourseTitle.From("Kühlkette 2"));
    }

    [Fact]
    public void Retiring_a_lower_version_leaves_the_highest_current()
    {
        var older = Version(1, "Kühlkette 1");
        var newer = Version(2, "Kühlkette 2");

        var published = PublishedCourse.Of(course, [older, newer], [Retirement(older.Id)]).ShouldNotBeNull();

        published.State.ShouldBe(PublishedCourseState.Available);
        published.CurrentVersion().ShouldNotBeNull().ShouldBeSameAs(newer);
    }

    [Fact]
    public void A_retirement_of_a_version_that_has_not_arrived_changes_nothing()
    {
        var first = Version(1, "Kühlkette");

        var published = PublishedCourse.Of(
            course,
            [first],
            [Retirement(CourseVersionIdentifier.From(Guid.CreateVersion7()))]).ShouldNotBeNull();

        published.State.ShouldBe(PublishedCourseState.Available);
        published.CurrentVersion().ShouldNotBeNull().ShouldBeSameAs(first);
    }

    [Fact]
    public void A_retirement_that_arrived_before_its_version_retires_it_once_it_arrives()
    {
        var first = Version(1, "Kühlkette 1");
        var second = Version(2, "Kühlkette 2");
        var retirementOfSecond = Retirement(second.Id);

        var beforeItArrived = PublishedCourse.Of(course, [first], [retirementOfSecond]).ShouldNotBeNull();
        var onceItArrived = PublishedCourse.Of(course, [first, second], [retirementOfSecond]).ShouldNotBeNull();

        beforeItArrived.State.ShouldBe(PublishedCourseState.Available);
        beforeItArrived.CurrentVersion().ShouldNotBeNull().ShouldBeSameAs(first);
        onceItArrived.State.ShouldBe(PublishedCourseState.Retired);
        onceItArrived.CurrentVersion().ShouldBeNull();
        onceItArrived.Latest.ShouldBeSameAs(second);
    }

    [Fact]
    public void A_retirement_of_an_older_version_that_arrived_first_leaves_the_highest_current()
    {
        var first = Version(1, "Kühlkette 1");
        var second = Version(2, "Kühlkette 2");
        var retirementOfFirst = Retirement(first.Id);

        var published = PublishedCourse.Of(course, [first, second], [retirementOfFirst]).ShouldNotBeNull();

        published.State.ShouldBe(PublishedCourseState.Available);
        published.CurrentVersion().ShouldNotBeNull().ShouldBeSameAs(second);
    }

    [Fact]
    public void A_version_of_another_course_is_refused()
    {
        var other = CourseVersion.Published(
            CourseVersionIdentifier.From(Guid.CreateVersion7()),
            CourseIdentifier.From(Guid.CreateVersion7()),
            VersionNumber.From(1),
            CourseTitle.From("Hygiene"),
            ValidityMonths.From(12));

        Should.Throw<GuardException>(() => PublishedCourse.Of(course, [Version(1, "Kühlkette"), other], []));
    }

    [Fact]
    public void A_retirement_of_another_course_is_refused()
    {
        var other = CourseVersionRetirement.Of(
            CourseVersionIdentifier.From(Guid.CreateVersion7()),
            CourseIdentifier.From(Guid.CreateVersion7()));

        Should.Throw<GuardException>(() => PublishedCourse.Of(course, [Version(1, "Kühlkette")], [other]));
    }

    private CourseVersion Version(
        int number,
        string title) =>
        CourseVersion.Published(
            CourseVersionIdentifier.From(Guid.CreateVersion7()),
            course,
            VersionNumber.From(number),
            CourseTitle.From(title),
            ValidityMonths.From(24));

    private CourseVersionRetirement Retirement(CourseVersionIdentifier version) =>
        CourseVersionRetirement.Of(version, course);
}

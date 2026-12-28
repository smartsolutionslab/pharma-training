using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Consumers;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Courses;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Tests.Courses;

/// <summary>
/// #547: Compliance takes a published version from <see cref="CourseVersionPublishedV3"/>, with V2's guards, its
/// (course, number) conflict check and the course's description, and never reads the content, which travels by claim
/// check (docs/adr/0054): stored once, as it first arrived (ADR 0019, ADR 0051).
/// </summary>
public class CourseVersionPublishedV3ConsumerTests
{
    [Fact]
    public async Task A_published_version_is_stored_once_the_unit_of_work_commits()
    {
        var store = new InMemoryCourseVersionStore();
        var courseId = Guid.CreateVersion7();
        var courseVersionId = Guid.CreateVersion7();

        await new CourseVersionPublishedV3Consumer(store, store).HandleAsync(
            CourseVersionEvents.PublishedV3(courseId, courseVersionId, 3, "Kühlkette in der Apotheke", 12),
            TestContext.Current.CancellationToken);

        var version = store.Versions.ShouldHaveSingleItem();
        version.Id.ShouldBe(CourseVersionIdentifier.From(courseVersionId));
        version.Course.ShouldBe(CourseIdentifier.From(courseId));
        version.Number.ShouldBe(VersionNumber.From(3));
        version.Title.ShouldBe(CourseTitle.From("Kühlkette in der Apotheke"));
        version.Validity.ShouldBe(ValidityMonths.From(12));
        store.Retirements.ShouldBeEmpty();
        store.Commits.ShouldBe(1);
    }

    [Fact]
    public async Task The_description_is_stored_as_it_was_sent()
    {
        var store = new InMemoryCourseVersionStore();
        const string description = " Hygiene in der Apotheke:\nHände, Flächen, Geräte. ";

        await new CourseVersionPublishedV3Consumer(store, store).HandleAsync(
            CourseVersionEvents.PublishedV3(Guid.CreateVersion7(), Guid.CreateVersion7(), 1, "Hygiene", description),
            TestContext.Current.CancellationToken);

        store.Versions.ShouldHaveSingleItem().Description.ShouldBe(CourseDescription.From(description));
    }

    [Fact]
    public async Task A_version_published_without_a_description_is_stored_without_one()
    {
        var store = new InMemoryCourseVersionStore();

        await new CourseVersionPublishedV3Consumer(store, store).HandleAsync(
            CourseVersionEvents.PublishedV3(Guid.CreateVersion7(), Guid.CreateVersion7(), 1, "Hygiene"),
            TestContext.Current.CancellationToken);

        store.Versions.ShouldHaveSingleItem().Description.ShouldBeNull();
    }

    [Fact]
    public async Task A_description_as_long_as_editorial_allows_is_stored()
    {
        var store = new InMemoryCourseVersionStore();
        var description = new string('a', 500);

        await new CourseVersionPublishedV3Consumer(store, store).HandleAsync(
            CourseVersionEvents.PublishedV3(Guid.CreateVersion7(), Guid.CreateVersion7(), 1, "Hygiene", description),
            TestContext.Current.CancellationToken);

        store.Versions.ShouldHaveSingleItem().Description.ShouldBe(CourseDescription.From(description));
    }

    [Theory]
    [InlineData("longer than editorial allows")]
    [InlineData("holding a NUL character")]
    [InlineData("blank")]
    [InlineData("empty")]
    public async Task A_description_that_is_too_long_blank_or_holds_a_nul_character_is_refused_by_its_name_and_nothing_stored(string what)
    {
        var store = new InMemoryCourseVersionStore();
        var description = what switch
        {
            "longer than editorial allows" => new string('a', 501),
            "holding a NUL character" => "Hygiene\0in der Apotheke",
            "blank" => "   ",
            "empty" => string.Empty,
            _ => throw new InvalidOperationException($"{what} is no description this test knows."),
        };

        await RefusedAsync(
            store,
            CourseVersionEvents.PublishedV3(Guid.CreateVersion7(), Guid.CreateVersion7(), 1, "Hygiene", description),
            nameof(CourseVersionPublishedV3.Description));
    }

    [Fact]
    public async Task A_second_delivery_with_another_description_changes_nothing()
    {
        var store = new InMemoryCourseVersionStore();
        var consumer = new CourseVersionPublishedV3Consumer(store, store);
        var first = CourseVersionEvents.PublishedV3(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            1,
            "Hygiene",
            "Erste Beschreibung");

        await consumer.HandleAsync(first, TestContext.Current.CancellationToken);
        await consumer.HandleAsync(
            first with { Description = "Zweite Beschreibung" },
            TestContext.Current.CancellationToken);
        await consumer.HandleAsync(first with { Description = null }, TestContext.Current.CancellationToken);

        store.Versions.ShouldHaveSingleItem().Description.ShouldBe(CourseDescription.From("Erste Beschreibung"));
        store.Commits.ShouldBe(1);
    }

    [Fact]
    public async Task A_version_delivered_twice_is_stored_once_as_it_first_arrived_and_nothing_more_is_committed()
    {
        var store = new InMemoryCourseVersionStore();
        var consumer = new CourseVersionPublishedV3Consumer(store, store);
        var first = CourseVersionEvents.PublishedV3(Guid.CreateVersion7(), Guid.CreateVersion7(), 1, "Erste Fassung");

        await consumer.HandleAsync(first, TestContext.Current.CancellationToken);
        await consumer.HandleAsync(
            CourseVersionEvents.PublishedV3(first.CourseId, first.CourseVersionId, 1, "Zweite Fassung", 36),
            TestContext.Current.CancellationToken);

        var version = store.Versions.ShouldHaveSingleItem();
        version.Title.ShouldBe(CourseTitle.From("Erste Fassung"));
        version.Validity.ShouldBe(ValidityMonths.From(24));
        store.Commits.ShouldBe(1);
    }

    [Fact]
    public async Task Two_versions_of_one_course_arriving_newer_first_are_both_stored_and_the_newer_is_current()
    {
        var store = new InMemoryCourseVersionStore();
        var consumer = new CourseVersionPublishedV3Consumer(store, store);
        var courseId = Guid.CreateVersion7();
        var newer = Guid.CreateVersion7();

        await consumer.HandleAsync(
            CourseVersionEvents.PublishedV3(courseId, newer, 2, "Hygiene 2"),
            TestContext.Current.CancellationToken);
        await consumer.HandleAsync(
            CourseVersionEvents.PublishedV3(courseId, Guid.CreateVersion7(), 1, "Hygiene 1"),
            TestContext.Current.CancellationToken);

        store.Versions.Select(version => version.Number.Value).Order().ShouldBe([1, 2]);
        var course = (await store.FindCourseAsync(
            CourseIdentifier.From(courseId),
            TestContext.Current.CancellationToken)).ShouldNotBeNull();
        course.CurrentVersion().ShouldNotBeNull().Id.ShouldBe(CourseVersionIdentifier.From(newer));
        course.Title.ShouldBe(CourseTitle.From("Hygiene 2"));
    }

    [Fact]
    public async Task Another_version_with_a_number_its_course_already_has_is_refused_naming_the_stored_version_and_nothing_more_stored()
    {
        var store = new InMemoryCourseVersionStore();
        var consumer = new CourseVersionPublishedV3Consumer(store, store);
        var courseId = Guid.CreateVersion7();
        var stored = CourseVersionEvents.PublishedV3(courseId, Guid.CreateVersion7(), 2, "Hygiene 2");
        await consumer.HandleAsync(stored, TestContext.Current.CancellationToken);
        var conflicting = CourseVersionEvents.PublishedV3(
            courseId,
            Guid.CreateVersion7(),
            2,
            "Hygiene 2, noch einmal",
            "Andere Beschreibung");

        var refused = await Should.ThrowAsync<InvalidOperationException>(() => consumer.HandleAsync(
            conflicting,
            TestContext.Current.CancellationToken));

        refused.Message.ShouldContain(conflicting.CourseVersionId.ToString());
        refused.Message.ShouldContain(stored.CourseVersionId.ToString());
        refused.Message.ShouldContain(courseId.ToString());
        store.Versions.ShouldHaveSingleItem().Id.ShouldBe(CourseVersionIdentifier.From(stored.CourseVersionId));
        store.Commits.ShouldBe(1);
    }

    [Fact]
    public async Task A_version_whose_claim_check_has_long_expired_is_stored_since_compliance_never_reads_the_content()
    {
        var store = new InMemoryCourseVersionStore();
        var published = CourseVersionEvents.PublishedV3(Guid.CreateVersion7(), Guid.CreateVersion7(), 1, "Hygiene");

        await new CourseVersionPublishedV3Consumer(store, store).HandleAsync(
            published,
            TestContext.Current.CancellationToken);

        store.Versions.ShouldHaveSingleItem();
        store.Commits.ShouldBe(1);
    }

    [Fact]
    public async Task A_version_without_a_claim_check_is_stored_since_compliance_keeps_no_chapter()
    {
        var store = new InMemoryCourseVersionStore();
        var published = CourseVersionEvents.PublishedV3(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            1,
            "Hygiene") with
        { Content = null! };

        await new CourseVersionPublishedV3Consumer(store, store).HandleAsync(
            published,
            TestContext.Current.CancellationToken);

        store.Versions.ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData(nameof(CourseVersionPublishedV3.CourseId))]
    [InlineData(nameof(CourseVersionPublishedV3.CourseVersionId))]
    public async Task An_empty_id_is_refused_by_its_name_and_nothing_stored(string field)
    {
        var store = new InMemoryCourseVersionStore();
        var published = CourseVersionEvents.PublishedV3(
            field == nameof(CourseVersionPublishedV3.CourseId) ? Guid.Empty : Guid.CreateVersion7(),
            field == nameof(CourseVersionPublishedV3.CourseVersionId) ? Guid.Empty : Guid.CreateVersion7(),
            1,
            "Hygiene");

        await RefusedAsync(store, published, field);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Kühl\0kette")]
    public async Task A_missing_or_blank_title_or_one_holding_a_nul_character_is_refused_by_its_name_and_nothing_stored(string? title)
    {
        var store = new InMemoryCourseVersionStore();
        var published = CourseVersionEvents.PublishedV3(Guid.CreateVersion7(), Guid.CreateVersion7(), 1, title!);

        await RefusedAsync(store, published, nameof(CourseVersionPublishedV3.Title));
    }

    [Fact]
    public async Task A_title_as_long_as_editorial_allows_is_stored()
    {
        var store = new InMemoryCourseVersionStore();
        var title = new string('a', 150);

        await new CourseVersionPublishedV3Consumer(store, store).HandleAsync(
            CourseVersionEvents.PublishedV3(Guid.CreateVersion7(), Guid.CreateVersion7(), 1, title),
            TestContext.Current.CancellationToken);

        store.Versions.ShouldHaveSingleItem().Title.ShouldBe(CourseTitle.From(title));
    }

    [Fact]
    public async Task A_title_longer_than_editorial_allows_is_refused_by_its_name_and_nothing_stored()
    {
        var store = new InMemoryCourseVersionStore();
        var published = CourseVersionEvents.PublishedV3(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            1,
            new string('a', 151));

        await RefusedAsync(store, published, nameof(CourseVersionPublishedV3.Title));
    }

    [Fact]
    public async Task A_version_number_below_one_is_refused_by_its_name_and_nothing_stored()
    {
        var store = new InMemoryCourseVersionStore();
        var published = CourseVersionEvents.PublishedV3(Guid.CreateVersion7(), Guid.CreateVersion7(), 0, "Hygiene");

        await RefusedAsync(store, published, nameof(CourseVersionPublishedV3.VersionNumber));
    }

    [Fact]
    public async Task A_validity_below_one_month_is_refused_by_its_name_and_nothing_stored()
    {
        var store = new InMemoryCourseVersionStore();
        var published = CourseVersionEvents.PublishedV3(Guid.CreateVersion7(), Guid.CreateVersion7(), 1, "Hygiene", 0);

        await RefusedAsync(store, published, nameof(CourseVersionPublishedV3.ValidityMonths));
    }

    [Fact]
    public async Task No_message_is_refused_and_nothing_stored()
    {
        var store = new InMemoryCourseVersionStore();

        await Should.ThrowAsync<GuardException>(() => new CourseVersionPublishedV3Consumer(store, store).HandleAsync(
            null!,
            TestContext.Current.CancellationToken));

        store.Versions.ShouldBeEmpty();
        store.Commits.ShouldBe(0);
    }

    private static async Task RefusedAsync(
        InMemoryCourseVersionStore store,
        CourseVersionPublishedV3 published,
        string field)
    {
        var refused = await Should.ThrowAsync<GuardException>(() => new CourseVersionPublishedV3Consumer(
            store,
            store).HandleAsync(published, TestContext.Current.CancellationToken));

        refused.ParamName.ShouldBe(field);
        store.Versions.ShouldBeEmpty();
        store.Commits.ShouldBe(0);
    }
}

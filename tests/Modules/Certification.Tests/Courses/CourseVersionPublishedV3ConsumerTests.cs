using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.Consumers;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Certificates;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Courses;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Tests.Courses;

/// <summary>
/// Certification's copy of a published course version: its course, number, title and validity; stored once. #547: taken
/// from <see cref="CourseVersionPublishedV3"/>, whose content travels by claim check and which Certification never reads.
/// </summary>
public class CourseVersionPublishedV3ConsumerTests
{
    [Fact]
    public async Task A_published_version_is_stored_with_its_course_number_title_and_validity_once_the_unit_of_work_commits()
    {
        var store = new InMemoryCourseVersionStore();
        var courseId = Guid.CreateVersion7();
        var courseVersionId = Guid.CreateVersion7();

        await new CourseVersionPublishedV3Consumer(store, store).HandleAsync(
            CourseVersionEvents.PublishedV3(courseId, courseVersionId, 3, "Kühlkette in der Apotheke", 24),
            TestContext.Current.CancellationToken);

        var version = store.Versions.ShouldHaveSingleItem();
        version.Id.ShouldBe(CourseVersionIdentifier.From(courseVersionId));
        version.Course.ShouldBe(CourseIdentifier.From(courseId));
        version.Number.ShouldBe(CourseVersionNumber.From(3));
        version.Title.ShouldBe(CourseTitle.From("Kühlkette in der Apotheke"));
        version.Validity.ShouldBe(RecurrenceInterval.From(24));
        store.Commits.ShouldBe(1);
    }

    [Fact]
    public async Task A_version_delivered_twice_is_stored_once_as_it_first_arrived_and_nothing_more_is_committed()
    {
        var store = new InMemoryCourseVersionStore();
        var consumer = new CourseVersionPublishedV3Consumer(store, store);
        var first = CourseVersionEvents.PublishedV3(Guid.CreateVersion7(), Guid.CreateVersion7(), "Erste Fassung");

        await consumer.HandleAsync(first, TestContext.Current.CancellationToken);
        await consumer.HandleAsync(
            CourseVersionEvents.PublishedV3(first.CourseId, first.CourseVersionId, 2, "Zweite Fassung", 36),
            TestContext.Current.CancellationToken);

        var version = store.Versions.ShouldHaveSingleItem();
        version.Number.ShouldBe(CourseVersionNumber.From(1));
        version.Title.ShouldBe(CourseTitle.From("Erste Fassung"));
        version.Validity.ShouldBe(RecurrenceInterval.From(12));
        store.Commits.ShouldBe(1);
    }

    [Fact]
    public async Task A_version_whose_claim_check_has_long_expired_is_stored_since_certification_never_reads_the_content()
    {
        var store = new InMemoryCourseVersionStore();
        var published = CourseVersionEvents.PublishedV3(Guid.CreateVersion7(), Guid.CreateVersion7(), "Hygiene");

        await new CourseVersionPublishedV3Consumer(store, store).HandleAsync(
            published,
            TestContext.Current.CancellationToken);

        store.Versions.ShouldHaveSingleItem();
        store.Commits.ShouldBe(1);
    }

    [Fact]
    public async Task A_version_without_a_claim_check_is_stored_since_certification_keeps_no_chapter()
    {
        var store = new InMemoryCourseVersionStore();
        var published = CourseVersionEvents.PublishedV3(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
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

        await RefusedAsync(
            store,
            CourseVersionEvents.PublishedV3(Guid.CreateVersion7(), Guid.CreateVersion7(), title!),
            nameof(CourseVersionPublishedV3.Title));
    }

    [Fact]
    public async Task A_title_as_long_as_editorial_allows_is_stored()
    {
        var store = new InMemoryCourseVersionStore();
        var title = new string('a', 150);

        await new CourseVersionPublishedV3Consumer(store, store).HandleAsync(
            CourseVersionEvents.PublishedV3(Guid.CreateVersion7(), Guid.CreateVersion7(), title),
            TestContext.Current.CancellationToken);

        store.Versions.ShouldHaveSingleItem().Title.ShouldBe(CourseTitle.From(title));
    }

    [Fact]
    public async Task A_title_longer_than_editorial_allows_is_refused_by_its_name_and_nothing_stored()
    {
        var store = new InMemoryCourseVersionStore();

        await RefusedAsync(
            store,
            CourseVersionEvents.PublishedV3(Guid.CreateVersion7(), Guid.CreateVersion7(), new string('a', 151)),
            nameof(CourseVersionPublishedV3.Title));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(61)]
    public async Task A_validity_outside_one_to_sixty_months_is_refused_by_its_name_and_nothing_stored(int months)
    {
        var store = new InMemoryCourseVersionStore();

        await RefusedAsync(
            store,
            CourseVersionEvents.PublishedV3(Guid.CreateVersion7(), Guid.CreateVersion7(), "Hygiene", months),
            nameof(CourseVersionPublishedV3.ValidityMonths));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task A_version_number_below_one_is_refused_by_its_name_and_nothing_stored(int number)
    {
        var store = new InMemoryCourseVersionStore();

        await RefusedAsync(
            store,
            CourseVersionEvents.PublishedV3(Guid.CreateVersion7(), Guid.CreateVersion7(), number, "Hygiene", 12),
            nameof(CourseVersionPublishedV3.VersionNumber));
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

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Contracts.Catalog;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Application.Consumers;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Tests.CourseVersions;

/// <summary>
/// #547: Catalog takes a published version from <see cref="CourseVersionPublishedV3"/>, its chapters from the
/// <see cref="CourseVersionContentV1"/> document read through <see cref="IClaimCheckReads"/> into its own copy
/// (<c>course-versions/{version}/content-{sha256}.json</c>), stored once as it first arrived (ADR 0019, ADR 0054). A version
/// it already holds reads nothing; one whose claim check expired before Catalog copied it is asked for again with
/// <see cref="CatalogCourseVersionContentRequestedV1"/> and nothing stored; a document of another version, or one a
/// guard refuses, stores nothing.
/// </summary>
public class CourseVersionPublishedV3ConsumerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset Valid = Now.AddMinutes(15);

    private static readonly DateTimeOffset Expired = Now.AddDays(-3);

    private readonly FakeTimeProvider time = new(Now);

    private readonly InMemoryCourseVersionStore store = new();

    private readonly FakeClaimCheckReads claimChecks;

    public CourseVersionPublishedV3ConsumerTests() => claimChecks = new FakeClaimCheckReads(time);

    [Fact]
    public async Task A_published_version_is_stored_with_the_chapters_of_its_document_once_the_unit_of_work_commits()
    {
        var courseId = Guid.CreateVersion7();
        var courseVersionId = Guid.CreateVersion7();
        var chapters = CourseVersionEvents.ThreeChapters();
        var published = Publish(courseId, courseVersionId, 3, "Kühlkette in der Apotheke", chapters);

        await Consumer().HandleAsync(published, TestContext.Current.CancellationToken);

        var version = store.Stored.ShouldHaveSingleItem();
        version.Id.Value.ShouldBe(courseVersionId);
        version.CourseId.Value.ShouldBe(courseId);
        version.VersionNumber.Value.ShouldBe(3);
        version.Title.Value.ShouldBe("Kühlkette in der Apotheke");
        version.ValidityMonths.Value.ShouldBe(24);
        version.Chapters.Count.ShouldBe(3);
        foreach (var sent in chapters)
        {
            var chapter = version.Chapters.Single(stored => stored.Id.Value == sent.ChapterId);
            chapter.CourseVersionId.Value.ShouldBe(courseVersionId);
            chapter.Position.Value.ShouldBe(sent.Position);
            chapter.Title.Value.ShouldBe(sent.Title);
            chapter.Kind.ToString().ShouldBe(sent.Kind.ToString());
            (chapter.VideoDurationSeconds?.Value).ShouldBe(sent.VideoDurationSeconds);
            (chapter.Text?.Value).ShouldBe(sent.Text);
            (chapter.File?.Value).ShouldBe(sent.File);
        }

        store.Commits.ShouldBe(1);
        store.Published.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_document_is_read_from_the_released_url_into_a_copy_named_after_the_version_and_its_hash()
    {
        var courseVersionId = Guid.CreateVersion7();
        var published = Publish(
            Guid.CreateVersion7(),
            courseVersionId,
            1,
            "Hygiene",
            CourseVersionEvents.ThreeChapters());

        await Consumer().HandleAsync(published, TestContext.Current.CancellationToken);

        var (source, sha256, copy) = claimChecks.Reads.ShouldHaveSingleItem();
        source.ShouldBe(new BlobUrl(published.Content.ReadUrl, published.Content.ExpiresAt));
        sha256.ShouldBe(published.Content.Sha256);
        copy.ShouldBe(BlobName.From($"course-versions/{courseVersionId:D}/content-{published.Content.Sha256}.json"));
    }

    [Fact]
    public async Task A_version_whose_copy_catalog_already_holds_is_stored_from_that_copy_although_its_url_has_expired()
    {
        var courseVersionId = Guid.CreateVersion7();
        var chapters = CourseVersionEvents.ThreeChapters();
        var document = ContentDocuments.Serialize(new CourseVersionContentV1(courseVersionId, chapters));
        var content = CourseVersionEvents.Release(document, Expired);
        claimChecks.Copies[BlobName.From($"course-versions/{courseVersionId:D}/content-{content.Sha256}.json")] = document;

        await Consumer().HandleAsync(
            CourseVersionEvents.PublishedV3(Guid.CreateVersion7(), courseVersionId, 1, "Hygiene", content),
            TestContext.Current.CancellationToken);

        store.Stored.ShouldHaveSingleItem().Chapters.Select(chapter => chapter.Id.Value).ShouldBe(
            chapters.Select(chapter => chapter.ChapterId),
            ignoreOrder: true);
        store.Published.ShouldBeEmpty();
        claimChecks.CopiesMade.ShouldBe(0);
    }

    [Fact]
    public async Task A_version_released_again_with_a_new_url_is_read_through_the_same_copy()
    {
        var courseVersionId = Guid.CreateVersion7();
        var chapters = CourseVersionEvents.ThreeChapters();
        var first = Publish(Guid.CreateVersion7(), courseVersionId, 1, "Hygiene", chapters);
        var again = Publish(first.CourseId, courseVersionId, 1, "Hygiene", chapters);

        // The first attempt copies the document, then fails to commit; the redelivery is a release with a fresh URL.
        await new CourseVersionPublishedV3Consumer(
            new InMemoryCourseVersionStore(),
            new FailingCatalogUnitOfWork(),
            claimChecks,
            NullLogger<CourseVersionPublishedV3Consumer>.Instance).HandleAsync(
                first,
                TestContext.Current.CancellationToken)
            .ShouldThrowAsync<InvalidOperationException>();
        await Consumer().HandleAsync(again, TestContext.Current.CancellationToken);

        again.Content.ReadUrl.ShouldNotBe(first.Content.ReadUrl);
        claimChecks.Reads.Select(read => read.Copy).Distinct().ShouldHaveSingleItem();
        claimChecks.CopiesMade.ShouldBe(1);
        store.Stored.ShouldHaveSingleItem().Id.Value.ShouldBe(courseVersionId);
    }

    [Fact]
    public async Task A_version_whose_url_expired_before_catalog_copied_it_is_requested_again_and_nothing_stored()
    {
        var courseVersionId = Guid.CreateVersion7();
        var document = ContentDocuments.Serialize(new CourseVersionContentV1(
            courseVersionId,
            CourseVersionEvents.ThreeChapters()));
        var published = CourseVersionEvents.PublishedV3(
            Guid.CreateVersion7(),
            courseVersionId,
            1,
            "Hygiene",
            CourseVersionEvents.Release(document, Expired));

        await Consumer().HandleAsync(published, TestContext.Current.CancellationToken);

        store.Stored.ShouldBeEmpty();
        store.Published.ShouldHaveSingleItem().ShouldBeOfType<CatalogCourseVersionContentRequestedV1>().CourseVersionId.ShouldBe(courseVersionId);
        store.Commits.ShouldBe(1);
    }

    [Fact]
    public async Task A_version_already_stored_is_left_alone_and_its_content_is_not_read()
    {
        var courseId = Guid.CreateVersion7();
        var courseVersionId = Guid.CreateVersion7();
        var consumer = Consumer();
        await consumer.HandleAsync(
            Publish(courseId, courseVersionId, 1, "Erste Fassung", CourseVersionEvents.ThreeChapters()),
            TestContext.Current.CancellationToken);
        claimChecks.Reads.Clear();

        await consumer.HandleAsync(
            Publish(courseId, courseVersionId, 1, "Zweite Fassung", CourseVersionEvents.ThreeChapters()),
            TestContext.Current.CancellationToken);
        await consumer.HandleAsync(
            CourseVersionEvents.PublishedV3(
                courseId,
                courseVersionId,
                1,
                "Dritte Fassung",
                CourseVersionEvents.Release([], Expired)),
            TestContext.Current.CancellationToken);

        store.Stored.ShouldHaveSingleItem().Title.Value.ShouldBe("Erste Fassung");
        store.Commits.ShouldBe(1);
        store.Published.ShouldBeEmpty();
        claimChecks.Reads.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_document_of_another_version_is_refused_and_nothing_stored()
    {
        var courseVersionId = Guid.CreateVersion7();
        var document = ContentDocuments.Serialize(new CourseVersionContentV1(
            Guid.CreateVersion7(),
            CourseVersionEvents.ThreeChapters()));
        var content = CourseVersionEvents.Release(document, Valid);
        claimChecks.Serve(content.ReadUrl, document);

        var refused = await Should.ThrowAsync<GuardException>(() =>
            Consumer().HandleAsync(
                CourseVersionEvents.PublishedV3(Guid.CreateVersion7(), courseVersionId, 1, "Hygiene", content),
                TestContext.Current.CancellationToken));

        refused.ParamName.ShouldBe(nameof(CourseVersionContentV1.CourseVersionId));
        store.Stored.ShouldBeEmpty();
        store.Commits.ShouldBe(0);
    }

    [Fact]
    public async Task A_version_without_a_claim_check_is_refused_by_its_name_and_nothing_read()
    {
        var published = Publish(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            1,
            "Hygiene",
            CourseVersionEvents.ThreeChapters()) with
        { Content = null! };

        var refused = await Should.ThrowAsync<GuardException>(() => Consumer().HandleAsync(
            published,
            TestContext.Current.CancellationToken));

        refused.ParamName.ShouldBe(nameof(CourseVersionPublishedV3.Content));
        claimChecks.Reads.ShouldBeEmpty();
        store.Stored.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_description_is_stored_as_it_was_sent()
    {
        const string description = " Hygiene in der Apotheke:\nHände, Flächen, Geräte. ";

        await Consumer().HandleAsync(
            Publish(
                Guid.CreateVersion7(),
                Guid.CreateVersion7(),
                1,
                "Hygiene",
                CourseVersionEvents.ThreeChapters(),
                description),
            TestContext.Current.CancellationToken);

        (store.Stored.ShouldHaveSingleItem().Description?.Value).ShouldBe(description);
    }

    [Fact]
    public async Task A_version_published_without_a_description_is_stored_without_one()
    {
        await Consumer().HandleAsync(
            Publish(Guid.CreateVersion7(), Guid.CreateVersion7(), 1, "Hygiene", CourseVersionEvents.ThreeChapters()),
            TestContext.Current.CancellationToken);

        store.Stored.ShouldHaveSingleItem().Description.ShouldBeNull();
    }

    [Fact]
    public async Task A_description_as_long_as_editorial_allows_is_stored()
    {
        var description = new string('a', 500);

        await Consumer().HandleAsync(
            Publish(
                Guid.CreateVersion7(),
                Guid.CreateVersion7(),
                1,
                "Hygiene",
                CourseVersionEvents.ThreeChapters(),
                description),
            TestContext.Current.CancellationToken);

        CourseVersion.DescriptionMaxLength.ShouldBe(500);
        (store.Stored.ShouldHaveSingleItem().Description?.Value).ShouldBe(description);
    }

    [Theory]
    [InlineData("longer than editorial allows")]
    [InlineData("holding a NUL character")]
    [InlineData("blank")]
    [InlineData("empty")]
    public async Task A_description_that_is_too_long_blank_or_holds_a_nul_character_is_refused_by_its_name_and_nothing_stored(string what)
    {
        var description = what switch
        {
            "longer than editorial allows" => new string('a', 501),
            "holding a NUL character" => "Hygiene\0in der Apotheke",
            "blank" => "   ",
            "empty" => string.Empty,
            _ => throw new InvalidOperationException($"{what} is no description this test knows."),
        };
        var published = Publish(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            1,
            "Hygiene",
            CourseVersionEvents.ThreeChapters(),
            description);

        var refused = await Should.ThrowAsync<GuardException>(() => Consumer().HandleAsync(
            published,
            TestContext.Current.CancellationToken));

        refused.ParamName.ShouldBe(nameof(CourseVersionPublishedV3.Description));
        store.Stored.ShouldBeEmpty();
        store.Commits.ShouldBe(0);
    }

    [Theory]
    [InlineData(ChapterKindV1.Text, ChapterKind.Text)]
    [InlineData(ChapterKindV1.Pdf, ChapterKind.Pdf)]
    [InlineData(ChapterKindV1.Video, ChapterKind.Video)]
    public async Task Each_kind_of_chapter_is_stored_as_its_own_kind(
        ChapterKindV1 sent,
        ChapterKind stored)
    {
        IReadOnlyList<CourseChapterV1> chapters =
        [
            new CourseChapterV1(Guid.CreateVersion7(), 1, "Kapitel", sent, null, null, null),
        ];
        var published = Publish(Guid.CreateVersion7(), Guid.CreateVersion7(), 1, "Hygiene", chapters);

        await Consumer().HandleAsync(published, TestContext.Current.CancellationToken);

        store.Stored.ShouldHaveSingleItem().Chapters.ShouldHaveSingleItem().Kind.ShouldBe(stored);
    }

    [Fact]
    public async Task Two_versions_of_one_course_are_both_stored()
    {
        var courseId = Guid.CreateVersion7();
        var consumer = Consumer();

        await consumer.HandleAsync(
            Publish(courseId, Guid.CreateVersion7(), 2, "Hygiene 2", CourseVersionEvents.ThreeChapters()),
            TestContext.Current.CancellationToken);
        await consumer.HandleAsync(
            Publish(courseId, Guid.CreateVersion7(), 1, "Hygiene 1", CourseVersionEvents.ThreeChapters()),
            TestContext.Current.CancellationToken);

        store.Stored.Select(version => version.VersionNumber.Value).Order().ShouldBe([1, 2]);
    }

    [Theory]
    [InlineData("title")]
    [InlineData("chapter title")]
    [InlineData("text")]
    [InlineData("file")]
    public async Task A_string_holding_a_nul_character_is_refused_and_nothing_stored(string where)
    {
        var title = where == "title" ? "Kühl\0kette" : "Kühlkette";
        var chapter = new CourseChapterV1(
            Guid.CreateVersion7(),
            1,
            where == "chapter title" ? "Grund\0lagen" : "Grundlagen",
            ChapterKindV1.Text,
            null,
            where == "text" ? "# Grund\0lagen" : "# Grundlagen",
            where == "file" ? "blobs/\0.pdf" : null);
        var published = Publish(Guid.CreateVersion7(), Guid.CreateVersion7(), 1, title, [chapter]);

        await Should.ThrowAsync<GuardException>(() => Consumer().HandleAsync(
            published,
            TestContext.Current.CancellationToken));

        store.Stored.ShouldBeEmpty();
        store.Commits.ShouldBe(0);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task An_empty_course_or_version_id_is_refused_and_nothing_stored(
        bool emptyCourse,
        bool emptyVersion)
    {
        var published = Publish(
            emptyCourse ? Guid.Empty : Guid.CreateVersion7(),
            emptyVersion ? Guid.Empty : Guid.CreateVersion7(),
            1,
            "Hygiene",
            CourseVersionEvents.ThreeChapters());

        await Should.ThrowAsync<GuardException>(() => Consumer().HandleAsync(
            published,
            TestContext.Current.CancellationToken));

        store.Stored.ShouldBeEmpty();
        claimChecks.Reads.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("title")]
    [InlineData("chapter title")]
    [InlineData("empty chapter id")]
    [InlineData("repeated chapter id")]
    [InlineData("no chapter list")]
    public async Task A_missing_title_or_chapter_list_or_a_chapter_id_that_is_empty_or_repeated_is_refused_as_such_and_nothing_stored(string what)
    {
        var repeated = Guid.CreateVersion7();
        List<CourseChapterV1> chapters =
        [
            new CourseChapterV1(
                what == "empty chapter id" ? Guid.Empty : repeated,
                1,
                what == "chapter title" ? null! : "Grundlagen",
                ChapterKindV1.Text,
                null,
                "# Grundlagen",
                null),
            new CourseChapterV1(
                what == "repeated chapter id" ? repeated : Guid.CreateVersion7(),
                2,
                "Lagerung",
                ChapterKindV1.Text,
                null,
                "# Lagerung",
                null),
        ];
        var published = Publish(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            1,
            what == "title" ? null! : "Kühlkette",
            what == "no chapter list" ? null! : chapters);

        await Should.ThrowAsync<GuardException>(() => Consumer().HandleAsync(
            published,
            TestContext.Current.CancellationToken));

        store.Stored.ShouldBeEmpty();
        store.Commits.ShouldBe(0);
    }

    private CourseVersionPublishedV3Consumer Consumer() => new(
        store,
        store,
        claimChecks,
        NullLogger<CourseVersionPublishedV3Consumer>.Instance);

    /// <summary>Editorial's release of the version: its document served behind a URL valid for 15 minutes, and V3 naming it.</summary>
    private CourseVersionPublishedV3 Publish(
        Guid courseId,
        Guid courseVersionId,
        int versionNumber,
        string title,
        IReadOnlyList<CourseChapterV1> chapters,
        string? description = null)
    {
        var document = ContentDocuments.Serialize(new CourseVersionContentV1(courseVersionId, chapters));
        var content = CourseVersionEvents.Release(document, Valid);
        claimChecks.Serve(content.ReadUrl, document);
        return CourseVersionEvents.PublishedV3(courseId, courseVersionId, versionNumber, title, content, description);
    }
}

using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Contracts;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Consumers;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Courses;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Tests.Courses;

/// <summary>
/// #509: Compliance copies the thumbnail Editorial released into its own container, as Catalog does, under a name
/// derived from the version and the type, and records one row per version once the copy is there (ADR 0051, ADR 0002):
/// a row already recorded means nothing is copied again, whatever the URL; a copy that fails throws and records nothing,
/// so the message is retried and dead-lettered; a malformed message is refused by its field's name before anything is
/// copied, and the refusal never carries the URL, a bearer credential.
/// </summary>
public class CourseThumbnailReleasedV1ConsumerTests
{
    private static readonly DateTimeOffset ExpiresAt = new(2026, 12, 1, 14, 15, 0, TimeSpan.Zero);

    private readonly InMemoryCourseVersionStore store = new();

    private readonly IBlobCopies copies = Substitute.For<IBlobCopies>();

    public CourseThumbnailReleasedV1ConsumerTests()
    {
        copies.CopyFromAsync(
            Arg.Any<BlobUrl>(),
            Arg.Any<BlobName>(),
            Arg.Any<CancellationToken>()).Returns(BlobCopyOutcome.Copied);
    }

    [Fact]
    public async Task A_png_is_copied_from_the_released_url_to_its_derived_name()
    {
        var version = Guid.CreateVersion7();
        var released = Released(version, ThumbnailTypeV1.Png);

        await Consumer().HandleAsync(released, TestContext.Current.CancellationToken);

        await copies.Received(1).CopyFromAsync(
            new BlobUrl(released.ReadUrl, ExpiresAt),
            BlobName.From($"course-versions/{version:D}/thumbnail.png"),
            Arg.Any<CancellationToken>());
        copies.ReceivedCalls().Count().ShouldBe(1);
    }

    [Theory]
    [InlineData(ThumbnailTypeV1.Png, "png")]
    [InlineData(ThumbnailTypeV1.Jpeg, "jpg")]
    [InlineData(ThumbnailTypeV1.Webp, "webp")]
    public async Task Each_type_is_copied_under_its_own_extension(
        ThumbnailTypeV1 type,
        string extension)
    {
        var version = Guid.CreateVersion7();

        await Consumer().HandleAsync(Released(version, type), TestContext.Current.CancellationToken);

        await copies.Received(1).CopyFromAsync(
            Arg.Any<BlobUrl>(),
            BlobName.From($"course-versions/{version:D}/thumbnail.{extension}"),
            Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(ThumbnailTypeV1.Png, ThumbnailType.Png)]
    [InlineData(ThumbnailTypeV1.Jpeg, ThumbnailType.Jpeg)]
    [InlineData(ThumbnailTypeV1.Webp, ThumbnailType.Webp)]
    public async Task The_copy_is_recorded_with_its_type_and_committed_once(
        ThumbnailTypeV1 sent,
        ThumbnailType recorded)
    {
        var version = Guid.CreateVersion7();

        await Consumer().HandleAsync(Released(version, sent), TestContext.Current.CancellationToken);

        var thumbnail = store.Thumbnails.ShouldHaveSingleItem();
        thumbnail.Id.ShouldBe(CourseVersionIdentifier.From(version));
        thumbnail.Type.ShouldBe(recorded);
        store.Commits.ShouldBe(1);
    }

    [Fact]
    public async Task A_copy_already_there_is_recorded_as_copied()
    {
        var version = Guid.CreateVersion7();
        copies.CopyFromAsync(
            Arg.Any<BlobUrl>(),
            Arg.Any<BlobName>(),
            Arg.Any<CancellationToken>()).Returns(BlobCopyOutcome.AlreadyThere);

        await Consumer().HandleAsync(Released(version, ThumbnailTypeV1.Png), TestContext.Current.CancellationToken);

        store.Thumbnails.ShouldHaveSingleItem().Id.ShouldBe(CourseVersionIdentifier.From(version));
        store.Commits.ShouldBe(1);
    }

    /// <summary>
    /// ADR 0019: a republish releases the thumbnail again with a URL signed then, and an older release may arrive after a
    /// newer one with its URL expired. A recorded row is the deduplication: nothing is copied, the URL is not touched,
    /// and nothing more is recorded or committed.
    /// </summary>
    [Fact]
    public async Task A_version_whose_thumbnail_is_recorded_copies_nothing_and_records_nothing_more()
    {
        var version = Guid.CreateVersion7();
        var consumer = Consumer();
        await consumer.HandleAsync(Released(version, ThumbnailTypeV1.Png), TestContext.Current.CancellationToken);
        copies.ClearReceivedCalls();
        copies.CopyFromAsync(Arg.Any<BlobUrl>(), Arg.Any<BlobName>(), Arg.Any<CancellationToken>())
            .Returns<BlobCopyOutcome>(_ => throw new InvalidOperationException("The storage service refused the source: it expired."));

        await consumer.HandleAsync(Released(version, ThumbnailTypeV1.Png), TestContext.Current.CancellationToken);
        await consumer.HandleAsync(Released(version, ThumbnailTypeV1.Webp), TestContext.Current.CancellationToken);

        copies.ReceivedCalls().ShouldBeEmpty();
        store.Thumbnails.ShouldHaveSingleItem().Type.ShouldBe(ThumbnailType.Png);
        store.Commits.ShouldBe(1);
    }

    [Fact]
    public async Task A_thumbnail_released_before_its_version_has_arrived_is_copied_and_recorded()
    {
        var version = Guid.CreateVersion7();
        store.Versions.ShouldBeEmpty();

        await Consumer().HandleAsync(Released(version, ThumbnailTypeV1.Jpeg), TestContext.Current.CancellationToken);

        store.Thumbnails.ShouldHaveSingleItem().Id.ShouldBe(CourseVersionIdentifier.From(version));
    }

    [Fact]
    public async Task A_copy_that_fails_throws_and_records_nothing()
    {
        var failure = new InvalidOperationException("The storage service refused the source: it expired.");
        copies.CopyFromAsync(
            Arg.Any<BlobUrl>(),
            Arg.Any<BlobName>(),
            Arg.Any<CancellationToken>()).Returns<BlobCopyOutcome>(_ => throw failure);

        var thrown = await Should.ThrowAsync<InvalidOperationException>(() =>
            Consumer().HandleAsync(
                Released(Guid.CreateVersion7(), ThumbnailTypeV1.Png),
                TestContext.Current.CancellationToken));

        thrown.ShouldBeSameAs(failure);
        store.Thumbnails.ShouldBeEmpty();
        store.Commits.ShouldBe(0);
    }

    [Theory]
    [InlineData("an empty course version id", nameof(CourseThumbnailReleasedV1.CourseVersionId))]
    [InlineData("no type", nameof(CourseThumbnailReleasedV1.Type))]
    [InlineData("an unknown type", nameof(CourseThumbnailReleasedV1.Type))]
    [InlineData("no read url", nameof(CourseThumbnailReleasedV1.ReadUrl))]
    public async Task A_malformed_release_is_refused_by_its_field_before_anything_is_copied_and_without_its_url(
        string malformation,
        string field)
    {
        var wellFormed = Released(Guid.CreateVersion7(), ThumbnailTypeV1.Png);
        var malformed = malformation switch
        {
            "an empty course version id" => wellFormed with { CourseVersionId = Guid.Empty },
            "no type" => wellFormed with { Type = (ThumbnailTypeV1)0 },
            "an unknown type" => wellFormed with { Type = (ThumbnailTypeV1)99 },
            "no read url" => wellFormed with { ReadUrl = null! },
            _ => throw new InvalidOperationException($"{malformation} is no malformation this test knows."),
        };

        var refused = await Should.ThrowAsync<GuardException>(() => Consumer().HandleAsync(
            malformed,
            TestContext.Current.CancellationToken));

        refused.ParamName.ShouldBe(field);
        refused.ToString().ShouldNotContain("sig=");
        refused.ToString().ShouldNotContain(wellFormed.ReadUrl.Host);
        copies.ReceivedCalls().ShouldBeEmpty();
        store.Thumbnails.ShouldBeEmpty();
        store.Commits.ShouldBe(0);
    }

    private CourseThumbnailReleasedV1Consumer Consumer() => new(store, store, copies);

    /// <summary>The release as Editorial's unit of work publishes it, with a read URL on Editorial's container.</summary>
    private static CourseThumbnailReleasedV1 Released(
        Guid courseVersionId,
        ThumbnailTypeV1 type) =>
        new(
            courseVersionId,
            type,
            new Uri($"https://editorial.blob.example/editorial/course-versions/{courseVersionId:D}/thumbnails/{Guid.CreateVersion7():D}?sp=r&rsct=image%2Fpng&rscd=attachment&sig=secret-signature"),
            ExpiresAt)
        {
            Metadata = new EventMetadata(Guid.CreateVersion7(), ExpiresAt.AddMinutes(-15)),
        };
}

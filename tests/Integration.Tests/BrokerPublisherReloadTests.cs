namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// The publisher check runs on every attempt, also on an envelope Wolverine loads again from its storage (docs/adr/0011,
/// D5): "the header travels with the envelope into the inbox and the dead letters, so a recovered or replayed envelope is
/// checked the same way". So the publisher header and where the envelope came from must survive Wolverine's storage, or
/// a legitimate event is refused as forged the second time it is tried. The failure that makes Compliance try a
/// legitimate event again is a course version whose number its course already has under another id: the consumer
/// throws until the stored version is gone.
/// </summary>
[Trait("Module", "Compliance")]
public class BrokerPublisherReloadTests(AspireFixture aspire)
{
    private const string CourseVersionPublished = CourseVersionClaimChecks.PublishedType;

    private const string CourseVersionsById = "select count(*) from compliance.course_versions where id = @id";

    // Seven attempts take about a minute; the one after the conflict is gone comes within the next wait, at most 32 s.
    private static readonly TimeSpan HandledTimeout = TimeSpan.FromMinutes(2);

    [Fact]
    public async Task A_legitimate_course_version_is_handled_after_a_scheduled_retry()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var courseId = Guid.CreateVersion7();
        var stored = Published(courseId, 1);
        await ComplianceDatabase.DeliverAsync(
            aspire,
            CourseVersionPublished,
            await AnnouncedAsync(stored, cancellationToken),
            cancellationToken);
        var conflicting = Published(courseId, 1);
        var messageId = Guid.CreateVersion7();

        await ComplianceDatabase.SendAsync(
            aspire,
            CourseVersionPublished,
            await AnnouncedAsync(conflicting, cancellationToken),
            messageId,
            cancellationToken);
        await ComplianceDatabase.WaitUntilScheduledForRetryAsync(aspire, messageId, cancellationToken);
        await ComplianceDatabase.DeleteCourseVersionAsync(aspire, stored.CourseVersionId, cancellationToken);

        await ComplianceDatabase.WaitUntilHandledUnlessForgedAsync(
            aspire,
            messageId,
            HandledTimeout,
            cancellationToken);
        (await ComplianceDatabase.CountAsync(
            aspire,
            CourseVersionsById,
            conflicting.CourseVersionId,
            cancellationToken))
            .ShouldBe(
                1,
                $"Compliance did not store the course version {conflicting.CourseVersionId} it handled after a retry.");
    }

    [Fact]
    public async Task A_legitimate_course_version_is_handled_after_its_dead_letter_is_replayed()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var courseId = Guid.CreateVersion7();
        var stored = Published(courseId, 1);
        await ComplianceDatabase.DeliverAsync(
            aspire,
            CourseVersionPublished,
            await AnnouncedAsync(stored, cancellationToken),
            cancellationToken);
        var conflicting = Published(courseId, 1);
        var messageId = Guid.CreateVersion7();

        await ComplianceDatabase.SendAsync(
            aspire,
            CourseVersionPublished,
            await AnnouncedAsync(conflicting, cancellationToken),
            messageId,
            cancellationToken);
        var reason = await ComplianceDatabase.DeadLetteredAsync(aspire, messageId, cancellationToken);
        reason.ShouldContain(
            conflicting.CourseVersionId.ToString(),
            customMessage: $"The course version {conflicting.CourseVersionId} was dead-lettered for another reason than its conflict: {reason}");
        reason.ShouldContain(
            stored.CourseVersionId.ToString(),
            customMessage: $"The course version {conflicting.CourseVersionId} was dead-lettered for another reason than its conflict: {reason}");
        await ComplianceDatabase.DeleteCourseVersionAsync(aspire, stored.CourseVersionId, cancellationToken);
        await ComplianceDatabase.ReplayAsync(aspire, messageId, cancellationToken);

        await ComplianceDatabase.WaitUntilHandledUnlessForgedAsync(
            aspire,
            messageId,
            HandledTimeout,
            cancellationToken);
        (await ComplianceDatabase.CountAsync(
            aspire,
            CourseVersionsById,
            conflicting.CourseVersionId,
            cancellationToken))
            .ShouldBe(
                1,
                $"Compliance did not store the course version {conflicting.CourseVersionId} it handled after its dead letter was replayed.");
    }

    private static PublishedEvent Published(
        Guid courseId,
        int versionNumber)
    {
        IReadOnlyList<SentChapter> chapters =
        [
            new SentChapter(Guid.CreateVersion7(), 1, "Grundlagen", "Text", null, "# Grundlagen", null),
        ];

        return new(
            courseId,
            Guid.CreateVersion7(),
            versionNumber,
            $"Kühlkette {versionNumber} {Guid.CreateVersion7()}",
            24,
            chapters,
            new EventMetadata(Guid.CreateVersion7(), TimeProvider.System.GetUtcNow()));
    }

    /// <summary>The version as Editorial announces it in V3 (#547): its fields, and its chapters released by claim check.</summary>
    private Task<CourseVersionClaimChecks.Announcement> AnnouncedAsync(
        PublishedEvent published,
        CancellationToken cancellationToken) =>
        CourseVersionClaimChecks.AnnouncedAsync(
            aspire,
            published.CourseId,
            published.CourseVersionId,
            published.VersionNumber,
            published.Title,
            published.ValidityMonths,
            null,
            published.Chapters,
            published.Metadata.EventIdentifier,
            published.Metadata.OccurredAt,
            cancellationToken);

    private sealed record EventMetadata(
        Guid EventIdentifier,
        DateTimeOffset OccurredAt);

    private sealed record SentChapter(
        Guid ChapterId,
        int Position,
        string Title,
        string Kind,
        int? VideoDurationSeconds,
        string? Text,
        string? File);

    private sealed record PublishedEvent(
        Guid CourseId,
        Guid CourseVersionId,
        int VersionNumber,
        string Title,
        int ValidityMonths,
        IReadOnlyList<SentChapter> Chapters,
        EventMetadata Metadata);
}

using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Certificates;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Courses;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.Consumers;

/// <summary>
/// Stores a course version Editorial published (#547: from V3, whose content travels by claim check and is never read
/// here), once, with its course, number, title and validity; its chapters are
/// not kept. The number is printed on the certificate (#50). A version is published once, so a version already stored means its event was handled, whatever the event's
/// identifier or payload: a second delivery changes nothing, and the first one wins.
/// It deduplicates on the version id, not on <c>Metadata.EventIdentifier</c>: for a fact only ever inserted that is stronger, since it also absorbs a re-publish under a new identifier.
/// </summary>
public sealed class CourseVersionPublishedV3Consumer(
    ICourseVersionStore versions,
    ICertificationUnitOfWork unitOfWork)
{
    public async Task HandleAsync(
        CourseVersionPublishedV3 message,
        CancellationToken cancellationToken)
    {
        // Refused here, each by its name, so a poison message dead-letters with a reason that says which field.
        Ensure.That(message).IsNotNull();
        Ensure.That(message.CourseId).IsNotEmpty();
        Ensure.That(message.CourseVersionId).IsNotEmpty();
        Ensure.That(message.VersionNumber).AtLeast(CourseVersionNumber.Minimum);
        Ensure.That(message.Title).IsNotNullOrWhiteSpace().HasMaxLength(CourseTitle.MaxLength).HasNoNulCharacter();
        Ensure.That(message.ValidityMonths).InRange(RecurrenceInterval.MinimumMonths, RecurrenceInterval.MaximumMonths);

        var version = message.ToCourseVersionIdentifier();
        if (await versions.ExistsAsync(version, cancellationToken)) return;

        versions.Add(CourseVersion.Published(
            version,
            message.ToCourseIdentifier(),
            message.ToCourseVersionNumber(),
            message.ToCourseTitle(),
            message.ToRecurrenceInterval()));
        await unitOfWork.CommitAsync(cancellationToken);
    }
}

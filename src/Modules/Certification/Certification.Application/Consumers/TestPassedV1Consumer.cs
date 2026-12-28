using Microsoft.Extensions.Logging;
using SmartSolutionsLab.PharmaTraining.Contracts.Assessment;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.IntegrationEvents;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Certificates;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Certificates.Events;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.Consumers;

/// <summary>
/// Issues the certificate for a passed test, once per attempt, from Certification's copies of the person's membership
/// and the course version, announces it as <c>CertificateIssuedV1</c> and requests its PDF as
/// <c>CertificateDocumentRequestedV1</c>, both in the same commit, so a refused commit sends neither (#50).
/// It deduplicates on the attempt id, not on <c>Metadata.EventIdentifier</c>: that also absorbs a re-publish under a new
/// identifier, and the unique index on the attempt refuses a concurrent delivery's second certificate, whose retry then
/// finds the first.
/// A copy that has not arrived yet, because the event overtook it, throws: Wolverine retries with backoff, and
/// dead-letters it to a replayable row once the retries run out.
/// A passed test of a person Certification erased (#115) is dropped, logged by the attempt without the name, before the
/// holder's name is looked up; the person is held before the tombstone is read, as the erasure holds them, so no
/// certificate is issued to a person whose certificates the erasure has just removed.
/// </summary>
public sealed partial class TestPassedV1Consumer(
    ICertificateStore certificates,
    IMembershipStore memberships,
    ICourseVersionStore courseVersions,
    IErasedPersonStore erased,
    ICertificationUnitOfWork unitOfWork,
    ILogger<TestPassedV1Consumer> logger)
{
    public async Task HandleAsync(
        TestPassedV1 message,
        CancellationToken cancellationToken)
    {
        // Refused here, each by its name, so a poison message dead-letters with a reason that says which field.
        Ensure.That(message).IsNotNull();
        Ensure.That(message.AttemptId).IsNotEmpty();
        Ensure.That(message.SessionId).IsNotEmpty();
        Ensure.That(message.PersonId).IsNotEmpty();
        Ensure.That(message.CourseId).IsNotEmpty();
        Ensure.That(message.CourseVersionId).IsNotEmpty();
        Ensure.That(message.ScorePercent).InRange(ScorePercent.Minimum, ScorePercent.Maximum);

        var attempt = message.ToAttemptIdentifier();
        if (await certificates.ExistsForAttemptAsync(attempt, cancellationToken)) return;

        var person = message.ToPersonIdentifier();
        await erased.HoldAsync(person, cancellationToken);
        if (await erased.IsErasedAsync(person, cancellationToken))
        {
            ErasedPersonDropped(logger, message.AttemptId);
            return;
        }

        if (await memberships.FindHolderNameAsync(person, cancellationToken) is not { } holderName)
        {
            throw new InvalidOperationException($"No membership of person {person} has arrived yet to name the holder of attempt {attempt}.");
        }

        var course = message.ToCourseIdentifier();
        var versionId = message.ToCourseVersionIdentifier();
        if (await courseVersions.FindAsync(versionId, cancellationToken) is not { } version)
        {
            throw new InvalidOperationException($"Course version {versionId} of attempt {attempt} has not arrived yet.");
        }

        if (version.Course != course)
        {
            throw new InvalidOperationException(
                $"Attempt {attempt} passed course version {versionId} of course {course}, but that version belongs to course {version.Course}.");
        }

        var certificate = Certificate.Issue(
            CertificateIdentifier.New(),
            attempt,
            person,
            holderName,
            course,
            versionId,
            version.Title,
            version.Number,
            version.Validity,
            message.ToScorePercent(),
            VerificationCodes.Next(),
            message.ToTimestamp());
        certificates.Add(certificate);
        foreach (var issued in certificate.DomainEvents.OfType<CertificateIssued>())
        {
            await unitOfWork.PublishAsync(issued.ToIntegrationEvent());
            await unitOfWork.PublishAsync(issued.ToDocumentRequest());
        }

        await unitOfWork.CommitAsync(cancellationToken);
        CertificateIssued(logger, certificate.Id.Value, message.AttemptId, message.CourseVersionId);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Attempt {Attempt} was passed by an erased person; no certificate is issued.")]
    private static partial void ErasedPersonDropped(
        ILogger logger,
        Guid attempt);

    [LoggerMessage(Level = LogLevel.Information, Message = "Certificate {Certificate} is issued for attempt {Attempt} at course version {CourseVersion}.")]
    private static partial void CertificateIssued(
        ILogger logger,
        Guid certificate,
        Guid attempt,
        Guid courseVersion);
}

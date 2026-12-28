using Microsoft.Extensions.Logging;
using SmartSolutionsLab.PharmaTraining.Contracts.Certification;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.IntegrationEvents;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments.Events;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Courses;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Members;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Progress;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Consumers;

/// <summary>
/// Completes every open or in-progress assignment of the person for the certificate's course, in every pharmacy and
/// whichever version the certificate is for, and announces each completion as AssignmentCompletedV1 in the same commit.
/// A certificate issued before an assignment was made does not fulfil it: that assignment stays active, nothing is
/// announced for it, and nothing is thrown, since a retry could never change the answer.
/// A recurring assignment's follow-up is requested in the same commit (AssignmentFollowUpRequestedV1, docs/adr/0026).
/// It deduplicates by state, not on <c>Metadata.EventIdentifier</c>: only active assignments are loaded and completing
/// makes them inactive, so the same certificate again, also re-published under a new identifier, finds nothing to do.
/// Two deliveries handled at once both load the same rows; the second commit loses on the row version
/// (docs/adr/0002-lost-updates-answer-409-through-the-use-case.md) and throws, nothing of it is saved or sent, and the
/// retry finds nothing active.
/// It also keeps a copy of the certificate, whether or not it completes anything, from which the dashboard tells that a
/// session of the course is finished (docs/adr/0028); that copy is deduplicated on the certificate id and saved in the
/// same commit, and two deliveries at once race only on its primary key: the loser throws and its retry finds the copy.
/// </summary>
public sealed partial class CertificateIssuedV1Consumer(
    IAssignmentStore assignments,
    ILearnerProgressStore progress,
    IComplianceUnitOfWork unitOfWork,
    ILogger<CertificateIssuedV1Consumer> logger)
{
    public async Task HandleAsync(
        CertificateIssuedV1 message,
        CancellationToken cancellationToken)
    {
        Ensure.That(message).IsNotNull();
        Ensure.That(message.CertificateId).IsNotEmpty();
        Ensure.That(message.PersonId).IsNotEmpty();
        Ensure.That(message.CourseId).IsNotEmpty();
        Ensure.That(message.CourseVersionId).IsNotEmpty();
        Ensure.That(message.IssuedAt).Satisfies(at => at != default, "must be set.");

        var certificate = message.ToCertificateIdentifier();
        var person = message.ToPersonIdentifier();
        var course = message.ToCourseIdentifier();
        var issuedAt = message.ToTimestamp();
        var kept = false;
        if (!await progress.HasCertificateAsync(certificate, cancellationToken))
        {
            progress.Add(IssuedCertificate.Of(
                certificate,
                person,
                course,
                message.ToCourseVersionIdentifier(),
                issuedAt));
            kept = true;
        }

        var active = await assignments.ActiveOfLearnerAsync(person, course, cancellationToken);
        List<AssignmentCompleted> completions = [];
        foreach (var assignment in active)
        {
            var completed = assignment.Complete(certificate, issuedAt);
            if (completed is AssignmentError refusal)
            {
                switch (refusal)
                {
                    case CertificatePredatesAssignment:
                        continue;
                    case AssignmentNotActive:
                    case DueDateInThePast:
                        throw new InvalidOperationException($"Assignment {assignment.Id} was loaded as active but refused certificate {certificate}: {refusal}.");
                }
            }

            foreach (var completion in assignment.DomainEvents.OfType<AssignmentCompleted>())
            {
                await unitOfWork.PublishAsync(completion.ToIntegrationEvent());
                if (assignment.Recurrence is not null)
                {
                    await unitOfWork.PublishAsync(completion.ToFollowUpRequest());
                }

                completions.Add(completion);
            }
        }

        if (!kept && completions.Count == 0) return;

        await unitOfWork.CommitAsync(cancellationToken);
        foreach (var completion in completions)
        {
            LogCompleted(
                logger,
                completion.Assignment.Value,
                completion.Pharmacy.Value,
                certificate.Value);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Assignment {Assignment} in pharmacy {Pharmacy} is completed by certificate {Certificate}.")]
    private static partial void LogCompleted(
        ILogger logger,
        Guid assignment,
        Guid pharmacy,
        Guid certificate);
}

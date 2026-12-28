using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Domain;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Certificates.Events;

[DeliberatelyUnhandled("TestPassedV1Consumer announces it as CertificateIssuedV1 and requests its PDF with CertificateDocumentRequestedV1 in the same commit; rendering must not be lost, so it is no reaction (docs/adr/0030).")]
public sealed record CertificateIssued(
    CertificateIdentifier Certificate,
    PersonIdentifier Holder,
    CourseIdentifier Course,
    CourseVersionIdentifier CourseVersion,
    Timestamp IssuedAt,
    CalendarDate ValidUntil) : IDomainEvent;

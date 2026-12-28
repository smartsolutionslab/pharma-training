using SmartSolutionsLab.PharmaTraining.Modules.Certification.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Certificates;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Tests.Exports;

/// <summary>
/// Certificates as an export reads them: version 3 of a yearly course, passed with 85 % by the holder at the instant
/// given, with their PDF still pending or stored at <c>certificates/{id}.pdf</c> as the renderer stores it.
/// </summary>
internal static class ExportCertificates
{
    public static Certificate Pending(
        PersonIdentifier holder,
        DateTimeOffset issuedAt,
        string holderName = "Anna Berger",
        string courseTitle = "Hygiene 2027")
    {
        var certificate = Certificate.Issue(
            CertificateIdentifier.New(),
            AttemptIdentifier.From(Guid.CreateVersion7()),
            holder,
            HolderName.From(holderName),
            CourseIdentifier.From(Guid.CreateVersion7()),
            CourseVersionIdentifier.From(Guid.CreateVersion7()),
            CourseTitle.From(courseTitle),
            CourseVersionNumber.From(3),
            RecurrenceInterval.Yearly,
            ScorePercent.From(85),
            VerificationCodes.Next(),
            Timestamp.From(issuedAt));
        certificate.ClearDomainEvents();
        return certificate;
    }

    public static Certificate Stored(
        PersonIdentifier holder,
        DateTimeOffset issuedAt,
        string holderName = "Anna Berger",
        string courseTitle = "Hygiene 2027")
    {
        var certificate = Pending(holder, issuedAt, holderName, courseTitle);
        certificate.AttachDocument(DocumentReference.From(LocationOf(certificate)));
        return certificate;
    }

    /// <summary>
    /// A certificate marked stored without a location: a row as a database could hold it (no constraint refuses it); the
    /// domain never writes it, since attaching a document sets both.
    /// </summary>
    public static Certificate StoredWithoutLocation(
        PersonIdentifier holder,
        DateTimeOffset issuedAt)
    {
        var certificate = Pending(holder, issuedAt);
        typeof(Certificate).GetProperty(nameof(Certificate.Document)).ShouldNotBeNull().SetValue(
            certificate,
            DocumentState.Stored);
        return certificate;
    }

    public static string LocationOf(Certificate certificate) => $"certificates/{certificate.Id.Value:D}.pdf";
}

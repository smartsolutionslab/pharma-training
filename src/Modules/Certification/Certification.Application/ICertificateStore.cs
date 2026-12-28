using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Certificates;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Memberships;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Retention;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Application;

/// <summary>
/// The certificates Certification issued; implemented in its Infrastructure project. What is added is saved when the
/// module's unit of work commits.
/// </summary>
public interface ICertificateStore
{
    /// <summary>Whether a certificate was issued for the attempt, the natural key of a passed test.</summary>
    Task<bool> ExistsForAttemptAsync(
        AttemptIdentifier attempt,
        CancellationToken cancellationToken);

    /// <summary>Whether the certificate is stored, read from the database whatever the context tracks.</summary>
    Task<bool> ExistsAsync(
        CertificateIdentifier id,
        CancellationToken cancellationToken);

    /// <summary>The certificate, tracked, to change it and save it with the module's unit of work; none when no certificate has the id.</summary>
    Task<Certificate?> LoadAsync(
        CertificateIdentifier id,
        CancellationToken cancellationToken);

    /// <summary>The certificate as stored, read without tracking, to answer a query; none when no certificate has the id.</summary>
    Task<Certificate?> FindAsync(
        CertificateIdentifier id,
        CancellationToken cancellationToken);

    /// <summary>The certificate the code names, read without tracking, if any.</summary>
    Task<Certificate?> FindByVerificationCodeAsync(
        VerificationCode code,
        CancellationToken cancellationToken);

    /// <summary>
    /// The certificates issued from <paramref name="issuedFrom"/> on and before <paramref name="issuedBefore"/> whose holder
    /// had a membership in the pharmacy at the instant of issue (started at or before it, not ended at or before it; an ending
    /// without a stored start is no membership), and that a pharmacy keeping certificates for <paramref name="keptFor"/>
    /// still keeps at <paramref name="keptAt"/> (<see cref="Certificate.IsKeptByPharmaciesAt"/>, docs/adr/0034 and 0039),
    /// read without tracking, oldest first, then by id, at most <paramref name="limit"/>. The limit counts only the
    /// certificates kept.
    /// </summary>
    Task<IReadOnlyList<Certificate>> IssuedInPharmacyAsync(
        PharmacyIdentifier pharmacy,
        Timestamp issuedFrom,
        Timestamp issuedBefore,
        Timestamp keptAt,
        RetentionPeriod keptFor,
        CertificateLimit limit,
        CancellationToken cancellationToken);

    /// <summary>
    /// A page of the holder's certificates, read without tracking, newest first (issued later, then the larger id), and
    /// how many the holder has in all.
    /// </summary>
    Task<PagedResult<Certificate>> ListForHolderAsync(
        PersonIdentifier holder,
        Page page,
        PageSize pageSize,
        CancellationToken cancellationToken);

    void Add(Certificate certificate);

    /// <summary>Every certificate issued to the holder, tracked, to remove the ones an erasure deletes (#115).</summary>
    Task<IReadOnlyList<Certificate>> OfHolderAsync(
        PersonIdentifier holder,
        CancellationToken cancellationToken);

    /// <summary>Deletes the certificate's row when the module's unit of work commits (#115).</summary>
    void Remove(Certificate certificate);
}

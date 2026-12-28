namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Application;

/// <summary>What the caller of a certificate export is told when the module refuses (#52).</summary>
public static class ExportFailures
{
    public static ApiError PharmacyNotFound(Guid id) => new CertificationPharmacyNotFound(id);

    /// <summary>The request named no pharmacy; nobody is a member of none, so it is not found like any other.</summary>
    public static ApiError PharmacyNotNamed() => new CertificationPharmacyNotFound(null);

    public static ApiError CapabilityMissing() => new CertificationCapabilityMissing();

    public static ApiError InvalidPeriod() => new InvalidExportPeriod();

    public static ApiError TooLarge() => new ExportTooLarge();
}

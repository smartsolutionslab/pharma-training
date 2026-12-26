using SmartSolutionsLab.PharmaTraining.Contracts.Certification;

namespace SmartSolutionsLab.PharmaTraining.Contracts.Tests.Certification;

public class CertificationEventsTests
{
    [Fact]
    public void CertificateIssuedV1_survives_the_wire()
    {
        var certificateIssued = new CertificateIssuedV1(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            new DateTimeOffset(2026, 11, 21, 10, 46, 0, TimeSpan.FromHours(1)),
            new DateOnly(2028, 11, 21));
        Wire.ShouldSurviveTheWire(certificateIssued);
    }

    /// <summary>#695: Certification asks itself to render a certificate's document by the certificate's id alone.</summary>
    [Fact]
    public void CertificateDocumentRequestedV1_survives_the_wire()
    {
        var id = Guid.CreateVersion7();

        var json = Wire.ShouldSurviveTheWire(new CertificateDocumentRequestedV1(id));

        json.ShouldContain($"\"certificateId\":\"{id}\"");
    }

    /// <summary>#695: Certification announces its step of an erasure by the erasure's id alone.</summary>
    [Fact]
    public void CertificationErasureCompletedV1_survives_the_wire()
    {
        var id = Guid.CreateVersion7();

        var json = Wire.ShouldSurviveTheWire(new CertificationErasureCompletedV1(id));

        json.ShouldContain($"\"erasureId\":\"{id}\"");
    }
}

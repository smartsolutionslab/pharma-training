using System.Globalization;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Certificates;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Memberships;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Tests.Certificates;

/// <summary>The values an endpoint takes from the route or the query bind themselves; what they refuse answers 400.</summary>
public class BoundValueTests
{
    private const string Id = "019ab0c4-6f3e-7d21-9c4b-2e5f8a1d3b70";

    [Fact]
    public void An_identifier_is_read_from_the_text_of_its_guid()
    {
        CertificateIdentifier.TryParse(Id, null, out var certificate).ShouldBeTrue();
        PharmacyIdentifier.TryParse(Id, null, out var pharmacy).ShouldBeTrue();

        certificate.ShouldBe(CertificateIdentifier.From(Guid.Parse(Id)));
        pharmacy.ShouldBe(PharmacyIdentifier.From(Guid.Parse(Id)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not-a-guid")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public void A_text_that_is_no_guid_or_the_empty_one_is_no_identifier(string? text)
    {
        CertificateIdentifier.TryParse(text, null, out _).ShouldBeFalse();
        PharmacyIdentifier.TryParse(text, null, out _).ShouldBeFalse();
    }

    [Fact]
    public void A_calendar_date_is_read_from_its_iso_form()
    {
        CalendarDate.TryParse("2027-03-02", CultureInfo.InvariantCulture, out var day).ShouldBeTrue();

        day.ShouldBe(CalendarDate.From(new DateOnly(2027, 3, 2)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("2027-02-30")]
    [InlineData("tomorrow")]
    public void A_text_that_is_no_day_is_no_calendar_date(string? text) =>
        CalendarDate.TryParse(text, CultureInfo.InvariantCulture, out _).ShouldBeFalse();
}

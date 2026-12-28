using SmartSolutionsLab.PharmaTraining.Modules.Certification.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.Documents;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.Exports;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Tests.Certificates;

/// <summary>The values the use cases make themselves refuse what would only fail later: a read of none, a file without a name, a relative link.</summary>
public class ApplicationValueTests
{
    [Fact]
    public void A_limit_is_at_least_one_certificate()
    {
        CertificateLimit.From(1).Value.ShouldBe(1);
        Should.Throw<GuardException>(() => CertificateLimit.From(0));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void A_blank_file_name_is_refused(string name)
    {
        Should.Throw<GuardException>(() => ExportFileName.From(name));
    }

    [Fact]
    public void A_verification_link_is_absolute()
    {
        var link = new Uri("https://app.example/verify/k7Qp2xV9");

        VerificationLink.From(link).Value.ShouldBe(link);
        Should.Throw<GuardException>(() => VerificationLink.From(new Uri("/verify/k7Qp2xV9", UriKind.Relative)));
        Should.Throw<GuardException>(() => VerificationLink.From(null!));
    }
}

using SmartSolutionsLab.PharmaTraining.Contracts.Organisation;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Consumers;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Tests.Erasures;

/// <summary>
/// The owner's alert about a burst of erasures (#514), in German plain text: it names the support account, the count,
/// the window and the latest erasure, says that nothing is stopped, and names no erased person, address or pharmacy.
/// </summary>
public class ErasureAlertMailsTests
{
    private static readonly EmailAddress Owner = EmailAddress.From("Alerts@Example.com");

    private readonly ErasureAlertMailRequestedV1 alert = new(
        Guid.CreateVersion7(),
        Guid.CreateVersion7(),
        new DateTimeOffset(2027, 5, 3, 12, 7, 0, TimeSpan.FromHours(2)),
        7,
        TimeSpan.FromHours(1));

    [Fact]
    public void The_alert_names_the_actor_the_count_the_window_and_the_latest_erasure()
    {
        var text = ErasureAlertMails.Compose(Owner, alert).Text;

        text.ShouldContain(
            $"Das Support-Konto {alert.RequestedBy} hat innerhalb von 60 Minuten 7 Löschungen personenbezogener Daten beauftragt.",
            Case.Sensitive);
        text.ShouldContain(
            $"Die letzte davon ist die Löschung {alert.ErasureId} vom 2027-05-03 10:07 UTC.",
            Case.Sensitive);
        text.ShouldContain("Dies ist ein Hinweis, keine Sperre: die Löschungen laufen weiter.", Case.Sensitive);
        text.ShouldContain("GET /organisation/erasures/{id}", Case.Sensitive);
        text.ShouldNotContain("@", Case.Sensitive);
        text.ShouldNotContain("Apotheke", Case.Sensitive);
    }

    [Fact]
    public void The_alert_goes_to_the_owner_with_its_subject()
    {
        var mail = ErasureAlertMails.Compose(Owner, alert);

        mail.To.ShouldBe("alerts@example.com");
        mail.Subject.ShouldBe("PharmaTraining: ungewöhnlich viele Löschungen durch ein Support-Konto");
    }
}

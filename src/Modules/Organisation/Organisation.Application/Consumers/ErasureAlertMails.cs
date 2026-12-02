using System.Globalization;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Mail;
using SmartSolutionsLab.PharmaTraining.Contracts.Organisation;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Consumers;

/// <summary>
/// The owner's alert about a burst of erasures by one support account (#514), in German plain text. It names the
/// account, the count, the window and the latest erasure, never an erased person, an address or a pharmacy
/// (docs/adr/0036: the log holds no personal data).
/// </summary>
public static class ErasureAlertMails
{
    public const string Subject = "PharmaTraining: ungewöhnlich viele Löschungen durch ein Support-Konto";

    public static OutgoingMail Compose(
        EmailAddress owner,
        ErasureAlertMailRequestedV1 alert)
    {
        Ensure.That(owner).IsNotNull();
        Ensure.That(alert).IsNotNull();

        var minutes = ((int)alert.Window.TotalMinutes).ToString(CultureInfo.InvariantCulture);
        var at = alert.RequestedAt.ToUniversalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        string[] lines =
        [
            "Guten Tag,",
            string.Empty,
            $"Das Support-Konto {alert.RequestedBy} hat innerhalb von {minutes} Minuten {alert.Count.ToString(CultureInfo.InvariantCulture)} Löschungen personenbezogener Daten beauftragt.",
            $"Die letzte davon ist die Löschung {alert.ErasureId} vom {at} UTC.",
            string.Empty,
            "Dies ist ein Hinweis, keine Sperre: die Löschungen laufen weiter.",
            "Die Einträge im Löschprotokoll lassen sich mit GET /organisation/erasures/{id} nachlesen.",
        ];
        return new OutgoingMail(owner.Value, Subject, string.Join("\n", lines));
    }
}

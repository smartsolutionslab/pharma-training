using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Mail;
using SmartSolutionsLab.PharmaTraining.Contracts.Organisation;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Consumers;

/// <summary>TODO(#514) stub for the red tests: the owner's alert about a burst of erasures, with no subject or text yet.</summary>
public static class ErasureAlertMails
{
    public static OutgoingMail Compose(EmailAddress owner, ErasureAlertMailRequestedV1 alert)
    {
        Ensure.That(owner).IsNotNull();
        Ensure.That(alert).IsNotNull();

        return new OutgoingMail(owner.Value, "TODO(#514)", "TODO(#514)");
    }
}

using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.InvitationRecipients;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Infrastructure;

/// <summary>
/// The keys of the erasure's transaction-scoped advisory locks (#513). Every path takes them in one order: the person,
/// then the addresses by ascending recipient id, then the requester, and only then an invitation's recipient and sender
/// rows. An address is named by its recipient id, never in clear (docs/adr/0004).
/// </summary>
public static class ErasureLocks
{
    /// <summary>Held by an erasure request, an acceptance and a registration of the person.</summary>
    public static string PersonKey(PersonId person)
    {
        Ensure.That(person).IsNotNull();
        return $"organisation.erasure-person:{person.Value:D}";
    }

    /// <summary>Held by an erasure request of the address's person and by an invitation or renewal to the address.</summary>
    public static string AddressKey(EmailAddress address)
    {
        Ensure.That(address).IsNotNull();
        return $"organisation.erasure-address:{InvitationRecipientId.For(address).Value:D}";
    }

    /// <summary>Held by an erasure request before its requester's erasures are counted (#514's review).</summary>
    public static string RequesterKey(PersonId requestedBy)
    {
        Ensure.That(requestedBy).IsNotNull();
        return $"organisation.erasure-requester:{requestedBy.Value:D}";
    }
}

using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using System.Net;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.InvitationRecipients;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.InvitationSenders;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;

/// <summary>Everything the pharmacies' use cases refuse, each with its own code.</summary>
public static class PharmacyFailures
{
    public static ApiError InvalidName() => new InvalidPharmacyName();

    public static ApiError InvalidJobFunction() => new InvalidJobFunction();

    public static ApiError InvalidMembershipRole() => new InvalidMembershipRole();

    public static ApiError IdentityIncomplete() => new IdentityIncomplete();

    public static ApiError NotFound(Guid id) => new PharmacyNotFound(id);

    public static ApiError CapabilityMissing() => new CapabilityMissing();

    public static ApiError MembershipNotFound(Guid id) => new MembershipNotFound(id);

    public static ApiError Changed(Guid id) => new PharmacyChanged(id);

    /// <summary>An accept lost the race to another change of the invitation; it names no pharmacy, which the caller does not belong to.</summary>
    public static ApiError InvitationChanged() => new InvitationChanged();

    /// <summary>Another save came at the same moment and PostgreSQL ended this one; try again.</summary>
    public static ApiError ConcurrentSave() => new OrganisationConcurrentSave();

    /// <summary>How a save of the pharmacy lost a race.</summary>
    public static ApiError LostRace(
        LostRace race,
        Guid id) => race switch
        {
            VersionMovedOn => Changed(id),
            SaveDeadlocked => ConcurrentSave(),
        };

    /// <summary>How the save of an acceptance lost a race.</summary>
    public static ApiError InvitationLostRace(LostRace race) => race switch
    {
        VersionMovedOn => InvitationChanged(),
        SaveDeadlocked => ConcurrentSave(),
    };

    public static ApiError InvalidEmail() => new InvalidEmail();

    public static ApiError OpenInvitationNotFound(Guid id) => new OpenInvitationNotFound(id);

    /// <summary>No pharmacy holds the link; the same answer as a pharmacy's <see cref="InvitationNotFound"/>, so the two cannot be told apart.</summary>
    public static ApiError InvitationLinkNotFound() => new InvitationLinkNotFound();

    public static ApiError EmailNotVerified() => new EmailNotVerified();

    public static ApiError InvalidInvitationToken() => new InvalidInvitationToken();

    /// <summary>The per-user limit on accepting invitations refused the request (docs/adr/0004).</summary>
    public static ApiError AcceptLimitReached() => new AcceptLimitReached();

    /// <summary>Invite's refusals, each case mapped; a new case fails the build until it is mapped here.</summary>
    public static ApiError From(InviteError error) => error switch
    {
        AlreadyMemberOrInvited already => ApiError.From(already, HttpStatusCode.Conflict),
        TooManyInvitationsToday tooMany => ApiError.RetryLater(
            tooMany,
            tooMany.RetryAt.Value,
            tooMany.RefusedAt.Value),
    };

    /// <summary>Renew's refusals, each case mapped; a new case fails the build until it is mapped here.</summary>
    public static ApiError From(RenewInvitationError error) => error switch
    {
        NoOpenInvitation none => ApiError.From(none, HttpStatusCode.NotFound),
        InvitationRenewedTooSoon tooSoon => ApiError.RetryLater(
            tooSoon,
            tooSoon.RetryAt.Value,
            tooSoon.RefusedAt.Value),
        TooManyInvitationsToday tooMany => ApiError.RetryLater(
            tooMany,
            tooMany.RetryAt.Value,
            tooMany.RefusedAt.Value),
    };

    /// <summary>The refusals of an operation on an open invitation, each case mapped; a new case fails the build until it is mapped here.</summary>
    public static ApiError From(OpenInvitationError error) => error switch
    {
        NoOpenInvitation none => ApiError.From(none, HttpStatusCode.NotFound),
    };

    /// <summary>The refusals of ending or changing a membership, each case mapped; a new case fails the build until it is mapped here.</summary>
    public static ApiError From(MembershipChangeError error) => error switch
    {
        NoActiveMembership none => ApiError.From(none, HttpStatusCode.NotFound),
        LastManagerCannotLeave last => ApiError.From(last, HttpStatusCode.Conflict),
    };

    /// <summary>The sender's refusal of another invitation mail; a new case fails the build until it is mapped here.</summary>
    public static ApiError From(SenderMailError error) => error switch
    {
        TooManyInvitationsSentToday tooManySent => ApiError.RetryLater(
            tooManySent,
            tooManySent.RetryAt.Value,
            tooManySent.RefusedAt.Value),
    };

    /// <summary>The recipient's refusal of another invitation mail; a new case fails the build until it is mapped here.</summary>
    public static ApiError From(RecipientMailError error) => error switch
    {
        RecipientMailedRecently recently => ApiError.RetryLater(
            recently,
            recently.RetryAt.Value,
            recently.RefusedAt.Value),
    };

    /// <summary>Accept's refusals, each case mapped; a new case fails the build until it is mapped here.</summary>
    public static ApiError From(AcceptInvitationError error) => error switch
    {
        InvitationNotFound => InvitationLinkNotFound(),
        InvitationExpired expired => ApiError.From(expired, HttpStatusCode.Gone),
        InvitationForAnotherAddress another => ApiError.From(another, HttpStatusCode.Forbidden),
        PersonAlreadyMember member => ApiError.From(member, HttpStatusCode.Conflict),
    };
}

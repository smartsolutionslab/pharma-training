using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;

/// <summary>Everything the erasure's use cases refuse, each with its own code.</summary>
public static class ErasureFailures
{
    /// <summary>The person is the last active manager of a pharmacy; another member must be made manager there first.</summary>
    public static ApiError LastManager() => new ErasureRefusedLastManager();

    /// <summary>A pharmacy's refusal to release the person, each case mapped; a new case fails the build until it is mapped here.</summary>
    public static ApiError From(ErasureReleaseError error) => error switch
    {
        LastManagerCannotLeave => LastManager(),
    };

    public static ApiError NotFound(ErasureIdentifier id) => new ErasureNotFound(id);

    /// <summary>Keycloak still has an account for the erased person, so the step <c>keycloak</c> is not recorded (#559).</summary>
    public static ApiError AccountExists() => new ErasureAccountExists();

    /// <summary>The erasure's confirmation is not handled yet, so Organisation has not forgotten the person (#573's review).</summary>
    public static ApiError ConfirmationPending() => new ErasureConfirmationPending();

    /// <summary>The erasure no longer knows its person, so the account's removal cannot be checked (#559).</summary>
    public static ApiError PersonUnknown() => new ErasurePersonUnknown();

    /// <summary>The person with the address or account has a pending erasure, so nothing new starts for them (#513).</summary>
    public static ApiError Pending() => new ErasurePending();

    /// <summary>How the save of an erasure lost a race; it names no pharmacy, since an erasure touches several.</summary>
    public static ApiError LostRace(LostRace race) => race switch
    {
        VersionMovedOn => PharmacyFailures.ConcurrentSave(),
        SaveDeadlocked => PharmacyFailures.ConcurrentSave(),
    };
}

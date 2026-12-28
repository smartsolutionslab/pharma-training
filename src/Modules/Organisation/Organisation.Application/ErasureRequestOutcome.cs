namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;

/// <summary>How a request came by the erasure it answers.</summary>
public enum ErasureRequestOutcome
{
    /// <summary>This request logged it.</summary>
    Logged,

    /// <summary>The person's erasure was pending already; nothing was logged.</summary>
    FoundPending,
}

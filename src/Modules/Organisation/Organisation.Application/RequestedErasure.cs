namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;

/// <summary>The erasure a request answers: its id, and whether this request created it or found it pending (#514).</summary>
public sealed record RequestedErasure(
    Guid Id,
    bool Created);

using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;

/// <summary>The erasure a request answers, and how the request came by it (#514).</summary>
public sealed record RequestedErasure(
    ErasureIdentifier Id,
    ErasureRequestOutcome Outcome);

using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;

/// <summary>A confirmation mail that is handled, and when.</summary>
/// <param name="Outcome">What became of it: mailed, refused or no address, never <see cref="ErasureConfirmation.Pending"/>.</param>
/// <param name="HandledAt">When it was handled.</param>
public sealed record HandledConfirmation(
    ErasureConfirmation Outcome,
    Timestamp HandledAt);

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;

/// <summary>Whether an erasure's confirmation mail is handled; a new state fails the build until it is handled.</summary>
public union ErasureConfirmationState(
    PendingConfirmation,
    HandledConfirmation);

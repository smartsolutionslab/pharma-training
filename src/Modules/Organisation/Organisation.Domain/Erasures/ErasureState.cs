namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;

/// <summary>Whether an erasure still holds its person; a new state fails the build until it is handled.</summary>
public union ErasureState(
    PendingErasure,
    CompletedErasure);

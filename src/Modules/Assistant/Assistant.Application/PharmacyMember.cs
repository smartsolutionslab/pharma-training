namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;

/// <summary>An active member of a pharmacy, as far as resolving a name needs: who they are and their name.</summary>
public sealed record PharmacyMember(
    Guid PersonId,
    string Name);

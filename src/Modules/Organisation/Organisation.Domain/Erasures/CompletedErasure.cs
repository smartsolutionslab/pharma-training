namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;

/// <summary>
/// An erasure that no longer holds its person: its step <c>keycloak</c> forgot them (#539), or, for one from before #539,
/// handling its confirmation did.
/// </summary>
public sealed record CompletedErasure;

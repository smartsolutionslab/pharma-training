using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;

/// <summary>
/// An erasure whose step <c>keycloak</c> is not recorded yet: it holds the person, so a second request finds it (#514) and
/// the person may neither accept an invitation nor register a pharmacy while their account can still sign in (#539).
/// </summary>
public sealed record PendingErasure(PersonIdentifier Person);

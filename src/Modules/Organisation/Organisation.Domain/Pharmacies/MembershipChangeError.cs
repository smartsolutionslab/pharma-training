namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

/// <summary>Every way <see cref="Pharmacy.EndMembership"/> and <see cref="Pharmacy.ChangeMembership"/> refuse; a new one fails the build until it is mapped.</summary>
public union MembershipChangeError(
    NoActiveMembership,
    LastManagerCannotLeave);

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

/// <summary>Every way <see cref="Pharmacy.ReleaseForErasure"/> and <see cref="Pharmacy.MayReleaseForErasure"/> refuse; a new one fails the build until it is mapped.</summary>
public union ErasureReleaseError(LastManagerCannotLeave);

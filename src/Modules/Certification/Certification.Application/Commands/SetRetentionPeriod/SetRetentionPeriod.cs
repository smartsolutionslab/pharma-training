using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Certificates;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Memberships;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Retention;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.Commands.SetRetentionPeriod;

/// <summary>
/// The pharmacy's manager sets how many years the pharmacy keeps a certificate in its view (#391). The
/// <paramref name="Period"/> is null where the years asked for are missing or out of range, which the handler says only
/// to a caller who may set it (#422).
/// </summary>
public sealed record SetRetentionPeriod(
    PharmacyIdentifier Pharmacy,
    RetentionPeriod? Period,
    PersonIdentifier Caller)
    : ICommand<Result<Unit>>;

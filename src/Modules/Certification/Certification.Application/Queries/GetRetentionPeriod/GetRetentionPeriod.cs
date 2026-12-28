using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Certificates;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Memberships;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.Queries.GetRetentionPeriod;

/// <summary>The retention period of the pharmacy, for its manager (#391).</summary>
public sealed record GetRetentionPeriod(
    PharmacyIdentifier PharmacyId,
    PersonIdentifier Caller) : IQuery<Result<CertificationRetentionPeriodDto>>;

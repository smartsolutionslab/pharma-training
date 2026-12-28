using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.DTOs;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Queries.GetErasure;

/// <summary>One erasure from the log, with its steps.</summary>
public sealed record GetErasure(ErasureIdentifier Id) : IQuery<Result<OrganisationErasureDto>>;

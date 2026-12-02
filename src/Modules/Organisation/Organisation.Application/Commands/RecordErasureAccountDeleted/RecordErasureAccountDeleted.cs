using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Commands.RecordErasureAccountDeleted;

/// <summary>
/// Support records an erasure's step <c>keycloak</c> once an administrator has removed the person's account by hand
/// (#559, owner decision (a)): the step the erasure of a staff or service account leaves open (docs/adr/0041).
/// </summary>
public sealed record RecordErasureAccountDeleted(ErasureId Erasure) : ICommand<Result<Unit, ApiError>>;

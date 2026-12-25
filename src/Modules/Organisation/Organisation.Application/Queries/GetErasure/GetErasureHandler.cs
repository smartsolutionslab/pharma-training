using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Queries.GetErasure;

public sealed class GetErasureHandler(IErasureStore erasures) : IQueryHandler<GetErasure, Result<OrganisationErasureDto>>
{
    private readonly IErasureStore erasures = erasures;

    public async Task<Result<OrganisationErasureDto>> HandleAsync(
        GetErasure query,
        CancellationToken cancellationToken)
    {
        Ensure.That(query).IsNotNull();

        if (query.Id == Guid.Empty) return ErasureFailures.NotFound(query.Id);

        if (await erasures.FindAsync(ErasureId.From(query.Id), cancellationToken) is not { } erasure)
        {
            return ErasureFailures.NotFound(query.Id);
        }

        return erasure.ToDto();
    }
}

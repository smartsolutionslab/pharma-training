using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes.ChosenPersons;

/// <summary>The handler the learner's [ChosenPerson] reason names, which would check the caller may ask about the learner.</summary>
public sealed class ProbeChosenLeftOutOfTheDocumentHandler : IQueryHandler<ProbeChosenLeftOutOfTheDocument, Result<string, ApiError>>
{
    public Task<Result<string, ApiError>> HandleAsync(
        ProbeChosenLeftOutOfTheDocument query,
        CancellationToken cancellationToken) =>
        Task.FromResult<Result<string, ApiError>>(Success("probe"));
}

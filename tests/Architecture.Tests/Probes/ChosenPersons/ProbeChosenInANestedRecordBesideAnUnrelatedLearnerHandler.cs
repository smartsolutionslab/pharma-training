using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes.ChosenPersons;

/// <summary>The handler the nested learner's [ChosenPerson] reason names, which would check the caller may ask about the learner.</summary>
public sealed class ProbeChosenInANestedRecordBesideAnUnrelatedLearnerHandler : IQueryHandler<ProbeChosenInANestedRecordBesideAnUnrelatedLearner, Result<string>>
{
    public Task<Result<string>> HandleAsync(
        ProbeChosenInANestedRecordBesideAnUnrelatedLearner query,
        CancellationToken cancellationToken) =>
        Task.FromResult<Result<string>>("probe");
}

using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.ReadModels;

/// <summary>
/// A <c>ContentCompletedV1</c> Assessment handled, by its event identifier: a redelivery, or a replay of the
/// dead-lettered event, finds it and changes nothing (docs/adr/0012).
/// </summary>
public sealed class HandledContentCompletion
{
    public required IntegrationEventIdentifier EventIdentifier { get; set; }

    public required LearningSessionIdentifier SessionId { get; set; }

    public required Timestamp HandledAt { get; set; }
}

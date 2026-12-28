namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure.Edge;

/// <summary>A person Compliance assigned; the assignment's id is not read.</summary>
[HoldsPrimitives("Compliance's JSON for a person it assigned; AssignAnswerMappings reads it into value objects.")]
internal sealed record AssignedAnswer(Guid PersonId);

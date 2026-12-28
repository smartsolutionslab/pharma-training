namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure.Edge;

/// <summary>A person Compliance refused, with its code; its message is not passed on.</summary>
[HoldsPrimitives("Compliance's JSON for a person it refused; AssignAnswerMappings reads it into value objects.")]
internal sealed record RefusedAnswer(
    Guid PersonId,
    string Code);

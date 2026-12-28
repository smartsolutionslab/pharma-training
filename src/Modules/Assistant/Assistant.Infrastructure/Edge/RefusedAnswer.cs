namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure.Edge;

/// <summary>A person Compliance refused, with its code; its message is not passed on.</summary>
internal sealed record RefusedAnswer(
    Guid PersonId,
    string Code);

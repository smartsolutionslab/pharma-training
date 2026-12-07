namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;

/// <summary>A person Compliance did not assign the course to, and its code for why (<c>compliance.learner-…</c>).</summary>
public sealed record RefusedPerson(
    Guid PersonId,
    string Code);

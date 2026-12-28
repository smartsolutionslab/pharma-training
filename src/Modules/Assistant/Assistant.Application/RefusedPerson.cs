using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Assignments;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;

/// <summary>A person Compliance did not assign the course to, and its code for why (<c>compliance.learner-…</c>).</summary>
public sealed record RefusedPerson(
    PersonIdentifier PersonId,
    RefusalCode Code);

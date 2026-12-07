namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;

/// <summary>What Compliance did with an assignment: the people it assigned and those it refused, with its code.</summary>
public sealed record CourseAssignmentOutcome(
    IReadOnlyList<Guid> Assigned,
    IReadOnlyList<RefusedPerson> Refused);

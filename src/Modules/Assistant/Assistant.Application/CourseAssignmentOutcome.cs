using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Assignments;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;

/// <summary>What Compliance did with an assignment: the people it assigned and those it refused, with its code.</summary>
public sealed record CourseAssignmentOutcome(
    IReadOnlyList<PersonIdentifier> Assigned,
    IReadOnlyList<RefusedPerson> Refused);

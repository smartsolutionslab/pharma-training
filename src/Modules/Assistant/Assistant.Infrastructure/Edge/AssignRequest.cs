namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure.Edge;

/// <summary>What Compliance's assign endpoint takes, its <c>AssignComplianceCourseRequest</c>'s JSON shape.</summary>
[HoldsPrimitives("The JSON Compliance's assign endpoint takes; EdgeModules fills it from value objects alone.")]
internal sealed record AssignRequest(
    Guid CourseId,
    IReadOnlyList<Guid> PersonIds,
    DateOnly DueDate,
    int? RecurrenceMonths);

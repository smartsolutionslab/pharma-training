namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure.Edge;

/// <summary>What Compliance's assign endpoint takes, its <c>AssignComplianceCourseRequest</c>'s JSON shape.</summary>
internal sealed record AssignRequest(
    Guid CourseId,
    IReadOnlyList<Guid> PersonIds,
    DateOnly DueDate,
    int? RecurrenceMonths);

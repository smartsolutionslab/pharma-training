namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.DTOs;

/// <summary>One of the caller's active assignments on their dashboard: the course, its state today, its due date and the
/// course version to open, if any, and whether that continues a session already running; the description of the
/// course's latest version and a short-lived read URL on Compliance's copy of its thumbnail, each null when it has none
/// (docs/adr/0051).</summary>
public sealed record ComplianceMyAssignmentDto(
    Guid AssignmentId,
    Guid CourseId,
    string CourseTitle,
    ComplianceAssignmentState State,
    DateOnly DueDate,
    Guid? StartCourseVersionId,
    bool ContinuesSession,
    string? Description,
    Uri? ThumbnailUrl);

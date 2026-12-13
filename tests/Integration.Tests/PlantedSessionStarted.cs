namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// Learning's <c>SessionStarted</c> as it is stored (value objects as their values, the chapter lists as Guid arrays),
/// starting a new session's stream under its event type name with no marker and no envelope: the state a crash between
/// the start's append and its outbox commit leaves (#679). Integration.Tests references no module (AGENTS.md: no
/// per-module ProjectReference in a shared file).
/// </summary>
internal sealed record PlantedSessionStarted(
    Guid Session,
    Guid Learner,
    Guid Course,
    Guid CourseVersion,
    IReadOnlyList<Guid> TextChapters,
    IReadOnlyList<Guid> PdfChapters,
    IReadOnlyList<Guid> VideoChapters,
    DateTimeOffset StartedAt);

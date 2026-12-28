using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Infrastructure.EventStore;

/// <summary>
/// A learning session as its events leave it, kept by an inline projection of its stream in the same transaction as
/// the stream: what the start looks up by learner and version, and what a session's reads answer. A stream older than the
/// projection has no view, or a blank one, which never saw the session start, once a later event reached it.
/// </summary>
[HoldsPrimitives("A Marten document of the inline projection, stored as JSON in this shape; a blank view of a stream older than the projection holds empty Guids, which no identifier accepts. Read through ToViewedSession.")]
public sealed class LearningSessionView
{
    public Guid Id { get; set; }

    public Guid LearnerId { get; set; }

    public Guid CourseId { get; set; }

    public Guid CourseVersionId { get; set; }

    public SessionStatus Status { get; set; }

    public DateTimeOffset StartedAt { get; set; }

    public List<LearningSessionChapterView> Chapters { get; set; } = [];
}

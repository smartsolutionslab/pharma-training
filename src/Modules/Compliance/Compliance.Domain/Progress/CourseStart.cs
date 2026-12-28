using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Courses;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Progress;

/// <summary>
/// The course version a learner opens for an assignment (decision "Matrix und Startversion", docs/adr/0028): a running
/// session's own version to resume, whatever became of that version since; else the course's current version to begin;
/// else none, when the latest version is retired.
/// </summary>
public sealed class CourseStart
{
    private CourseStart(
        CourseVersionIdentifier version,
        CourseStartKind kind)
    {
        Version = version;
        Kind = kind;
    }

    public CourseVersionIdentifier Version { get; }

    public CourseStartKind Kind { get; }

    public static CourseStart? For(
        LearningSessionStart? running,
        PublishedCourse course)
    {
        Ensure.That(course).IsNotNull();

        if (running is { } session)
        {
            Ensure.That(session.Course.ToString(), nameof(running)).Satisfies(
                _ => session.Course == course.Course,
                $"session {session.Id} belongs to another course than {course.Course}.");
            return new CourseStart(session.Version, CourseStartKind.Resume);
        }

        if (course.CurrentVersion() is not { } current) return null;

        return new CourseStart(current.Id, CourseStartKind.Begin);
    }
}

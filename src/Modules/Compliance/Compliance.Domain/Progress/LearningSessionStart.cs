using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Domain;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Courses;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Members;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Progress;

/// <summary>
/// Compliance's copy of a session Learning started: whose, of which course and version, and when. Learning owns it;
/// Compliance stores it once, as it first arrived, and never changes it (docs/adr/0028).
/// </summary>
public sealed class LearningSessionStart : Entity<LearningSessionIdentifier>
{
    private LearningSessionStart(
        LearningSessionIdentifier id,
        PersonIdentifier learner,
        CourseIdentifier course,
        CourseVersionIdentifier version,
        Timestamp startedAt)
        : base(id)
    {
        Learner = learner;
        Course = course;
        Version = version;
        StartedAt = startedAt;
    }

    public PersonIdentifier Learner { get; }

    public CourseIdentifier Course { get; }

    public CourseVersionIdentifier Version { get; }

    public Timestamp StartedAt { get; }

    public static LearningSessionStart Of(
        LearningSessionIdentifier id,
        PersonIdentifier learner,
        CourseIdentifier course,
        CourseVersionIdentifier version,
        Timestamp startedAt)
    {
        Ensure.That(id).IsNotNull();
        Ensure.That(learner).IsNotNull();
        Ensure.That(course).IsNotNull();
        Ensure.That(version).IsNotNull();
        Ensure.That(startedAt).IsNotNull();
        return new LearningSessionStart(id, learner, course, version, startedAt);
    }
}

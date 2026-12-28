using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.Consumers;

/// <summary>
/// Finds the session one of Assessment's test outcomes names. A session Learning does not hold, or one whose learner,
/// course or version differs from the outcome, is a fault that throws: it cannot become valid later.
/// </summary>
internal static class TestOutcomeSessions
{
    public static async Task<LearningSession> LoadAsync(
        ILearningAggregateStore sessions,
        TestOutcome outcome,
        CancellationToken cancellationToken)
    {
        var loaded = await sessions.LoadAsync<LearningSession>(outcome.Session, cancellationToken);
        if (loaded is not { } session)
        {
            throw new InvalidOperationException($"{outcome.Kind} names session {outcome.Session}, but Learning holds no session {outcome.Session}.");
        }

        Compare(outcome, "PersonId", outcome.Learner, session.Learner);
        Compare(outcome, "CourseId", outcome.Course, session.Course);
        Compare(outcome, "CourseVersionId", outcome.CourseVersion, session.CourseVersion);
        return session;
    }

    private static void Compare<TIdentifier>(
        TestOutcome outcome,
        string field,
        TIdentifier named,
        TIdentifier held)
        where TIdentifier : IValueObject<Guid>
    {
        if (!named.Equals(held))
        {
            throw new InvalidOperationException($"{outcome.Kind} for session {outcome.Session} names {field} {named}, but the session holds {held}.");
        }
    }
}

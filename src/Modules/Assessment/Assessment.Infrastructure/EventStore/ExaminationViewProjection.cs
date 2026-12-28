using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.ReadModels;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations.Events;
using Marten.Events.Aggregation;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Infrastructure.EventStore;

/// <summary>
/// Each examination's view, built from its stream and run inline, so it commits in the same transaction as the events:
/// the start answers its attempt from it (ADR 0064). A stream that existed before the projection gets a blank view at
/// its next event, without the attempts before it; every step tolerates that rather than fail the append, and a read
/// that misses the attempt replays the stream.
/// </summary>
public sealed class ExaminationViewProjection : SingleStreamProjection<ExaminationView, Guid>, IExaminationViewProjection
{
    public ExaminationView Create(ExaminationOpened opened)
    {
        Ensure.That(opened).IsNotNull();

        return new ExaminationView
        {
            Id = opened.Examination.Value,
            Opened = true,
            SessionId = opened.Session.Value,
            LearnerId = opened.Learner.Value,
            CourseVersionId = opened.CourseVersion.Value,
        };
    }

    public void Apply(
        AttemptStarted started,
        ExaminationView view)
    {
        Ensure.That(started).IsNotNull();
        Ensure.That(view).IsNotNull();

        var examinationAttemptView = new ExaminationAttemptView
        {
            Id = started.Attempt.Value,
            Number = started.Number.Value,
            QuestionIds = [.. started.Questions.Select(question => question.Value)],
        };
        view.Attempts.Add(examinationAttemptView);
    }

    public void Apply(
        QuestionAnswered answered,
        ExaminationView view)
    {
        Ensure.That(answered).IsNotNull();
        Ensure.That(view).IsNotNull();

        // An attempt that started before the projection is not in the view: its reads replay the stream.
        if (AttemptOf(view, answered.Attempt) is not { } attempt) return;

        attempt.Answers.RemoveAll(answer => answer.QuestionId == answered.Question.Value);
        var examinationAnswerView = new ExaminationAnswerView
        {
            QuestionId = answered.Question.Value,
            OptionIds = [.. answered.Chosen.Select(option => option.Value)],
        };
        attempt.Answers.Add(examinationAnswerView);
    }

    public void Apply(
        AttemptSubmitted submitted,
        ExaminationView view)
    {
        Ensure.That(submitted).IsNotNull();
        Ensure.That(view).IsNotNull();

        if (AttemptOf(view, submitted.Attempt) is not { } attempt) return;

        attempt.Closed = true;
    }

    public void Apply(
        ExaminationUnlocked unlocked,
        ExaminationView view)
    {
        Ensure.That(unlocked).IsNotNull();
        Ensure.That(view).IsNotNull();

        // The view holds no status or count since the unlock: the start's answer needs only the attempts.
    }

    public void Apply(
        ExaminationPassed passed,
        ExaminationView view)
    {
        Ensure.That(passed).IsNotNull();
        Ensure.That(view).IsNotNull();

        // The passing attempt is already closed by its AttemptSubmitted; the view holds no status.
    }

    public void Apply(
        ExaminationExhausted exhausted,
        ExaminationView view)
    {
        Ensure.That(exhausted).IsNotNull();
        Ensure.That(view).IsNotNull();

        // The last attempt is already closed by its AttemptSubmitted; the view holds no status or chapters to relearn.
    }

    private static ExaminationAttemptView? AttemptOf(
        ExaminationView view,
        AttemptIdentifier attempt) =>
        view.Attempts.Find(candidate => candidate.Id == attempt.Value);
}

using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.ReadModels;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Infrastructure.EventStore;

/// <summary>
/// A stored view as Assessment's own values. A blank view, which never saw its examination open, holds no session,
/// learner or version, only empty Guids, and maps to none: a read then replays the stream.
/// </summary>
public static class ExaminationViewMappings
{
    extension(ExaminationView view)
    {
        public ViewedExamination? ToViewedExamination()
        {
            Ensure.That(view).IsNotNull();

            if (!view.Opened) return null;

            return new ViewedExamination(
                LearningSessionIdentifier.From(view.SessionId),
                PersonIdentifier.From(view.LearnerId),
                CourseVersionIdentifier.From(view.CourseVersionId),
                [.. view.Attempts.Select(ToViewedAttempt)]);
        }
    }

    private static ViewedAttempt ToViewedAttempt(ExaminationAttemptView attempt)
    {
        var answers = attempt.Answers.ToDictionary(
            answer => QuestionVersionIdentifier.From(answer.QuestionId),
            answer => (IReadOnlyList<AnswerOptionIdentifier>)[.. answer.OptionIds.Select(AnswerOptionIdentifier.From)]);
        return new ViewedAttempt(
            AttemptIdentifier.From(attempt.Id),
            AttemptNumber.From(attempt.Number),
            [.. attempt.QuestionIds.Select(QuestionVersionIdentifier.From)],
            answers);
    }
}

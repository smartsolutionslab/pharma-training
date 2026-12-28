using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.ReadModels;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.DTOs;

/// <summary>
/// An examination as its learner's client shows it, from the aggregate and the version's copy. The copy holds the
/// solutions; only the questions' and options' ids, texts and types leave it, never which option is right, a
/// question's chapter or a verdict per question.
/// </summary>
public static class ExaminationMappings
{
    extension(Examination examination)
    {
        public AssessmentExaminationDto ToAssessmentExaminationDto(TestDefinitionCopy? copy)
        {
            Ensure.That(examination).IsNotNull();

            var last = examination.Attempts.LastOrDefault(attempt => attempt.State is AttemptClosed);
            return new AssessmentExaminationDto(
                examination.Id.Value,
                examination.Session.Value,
                examination.Course.Value,
                examination.CourseVersion.Value,
                ToStatus(examination.Status),
                examination.AttemptsSinceUnlock.Count,
                copy?.MaxAttempts,
                copy is not null && examination.CurrentAttempt is { } current ? current.ToAssessmentAttemptDto(copy) : null,
                copy is not null && last is { State: AttemptClosed closed }
                    ? examination.ToAssessmentAttemptResultDto(last, closed, copy)
                    : null);
        }
    }

    extension(TestAttempt attempt)
    {
        /// <summary>The attempt's questions in its stored order, each question's options in the order derived from the attempt's id (ADR 0022).</summary>
        public AssessmentAttemptDto ToAssessmentAttemptDto(TestDefinitionCopy copy)
        {
            Ensure.That(attempt).IsNotNull();
            Ensure.That(copy).IsNotNull();

            var questions = copy.Questions.ToDictionary(question => question.QuestionId);
            return new AssessmentAttemptDto(
                attempt.Id.Value,
                attempt.Number.Value,
                [.. attempt.Questions.Select(question => ToQuestionDto(
                    attempt.Id,
                    attempt.Answers.TryGetValue(question, out var chosen) ? chosen.Select(option => option.Value) : [],
                    questions[question.Value]))]);
        }
    }

    extension(ExaminationAttemptView attempt)
    {
        /// <summary>The viewed attempt as <see cref="TestAttempt"/>'s mapping shows it: questions in the stored order, options in the order derived from the attempt's id (ADR 0022).</summary>
        public AssessmentAttemptDto ToAssessmentAttemptDto(TestDefinitionCopy copy)
        {
            Ensure.That(attempt).IsNotNull();
            Ensure.That(copy).IsNotNull();

            var questions = copy.Questions.ToDictionary(question => question.QuestionId);
            var answers = attempt.Answers.ToDictionary(answer => answer.QuestionId, answer => answer.OptionIds);
            return new AssessmentAttemptDto(
                attempt.Id,
                attempt.Number,
                [.. attempt.QuestionIds.Select(question => ToQuestionDto(
                    AttemptIdentifier.From(attempt.Id),
                    answers.GetValueOrDefault(question) ?? [],
                    questions[question]))]);
        }
    }

    extension(ExaminationView view)
    {
        /// <summary>A started attempt of the viewed examination, with the session by which the examination is read.</summary>
        public AssessmentStartedAttemptDto ToAssessmentStartedAttemptDto(
            ExaminationAttemptView attempt,
            TestDefinitionCopy copy)
        {
            Ensure.That(view).IsNotNull();

            return new AssessmentStartedAttemptDto(view.SessionId, attempt.ToAssessmentAttemptDto(copy));
        }
    }

    extension(Examination examination)
    {
        /// <summary>A started attempt of the examination, replayed from its stream, with the session by which the examination is read.</summary>
        public AssessmentStartedAttemptDto ToAssessmentStartedAttemptDto(
            TestAttempt attempt,
            TestDefinitionCopy copy)
        {
            Ensure.That(examination).IsNotNull();

            return new AssessmentStartedAttemptDto(
                examination.Session.Value,
                attempt.ToAssessmentAttemptDto(copy));
        }

        /// <summary>
        /// A submitted attempt's result. The chapters to repeat are every chapter failed since the unlock once the
        /// examination is exhausted, the attempt's own failed chapters when it failed otherwise, and none when it passed.
        /// </summary>
        public AssessmentAttemptResultDto ToAssessmentAttemptResultDto(
            TestAttempt attempt,
            AttemptClosed closed,
            TestDefinitionCopy copy)
        {
            Ensure.That(examination).IsNotNull();
            Ensure.That(attempt).IsNotNull();
            Ensure.That(closed).IsNotNull();
            Ensure.That(copy).IsNotNull();

            var passed = closed.Outcome == AttemptOutcome.Passed;
            var toRepeat = passed
                ? []
                : examination.Status == ExaminationStatus.Exhausted ? examination.ChaptersToRelearn : closed.FailedChapters;
            return new AssessmentAttemptResultDto(
                attempt.Id.Value,
                attempt.Number.Value,
                closed.Score.Value,
                copy.PassingScorePercent,
                passed ? AssessmentAttemptOutcome.Passed : AssessmentAttemptOutcome.Failed,
                [.. toRepeat.Select(chapter => chapter.Value)],
                AttemptsLeft(examination, copy));
        }
    }

    private static int AttemptsLeft(
        Examination examination,
        TestDefinitionCopy copy) =>
        examination.Status is ExaminationStatus.Unlocked or ExaminationStatus.InAttempt
            ? Math.Max(0, copy.MaxAttempts - examination.AttemptsSinceUnlock.Count)
            : 0;

    /// <summary>A question of an attempt, replayed or viewed alike: its options in the order derived from the attempt's id (ADR 0022) and the learner's last answer.</summary>
    private static AssessmentAttemptQuestionDto ToQuestionDto(
        AttemptIdentifier attempt,
        IEnumerable<Guid> chosen,
        TestQuestionCopy question)
    {
        var texts = question.Options.ToDictionary(option => option.OptionId, option => option.Text);
        var options = AttemptShuffle.Options(
            attempt,
            question.Options.Select(option => AnswerOptionIdentifier.From(option.OptionId)));
        return new AssessmentAttemptQuestionDto(
            question.QuestionId,
            ToType(question.Type),
            question.Text,
            [.. options.Select(option => new AssessmentAnswerOptionDto(option.Value, texts[option.Value]))],
            [.. chosen]);
    }

    private static AssessmentExaminationStatus ToStatus(ExaminationStatus status) => status switch
    {
        ExaminationStatus.Locked => AssessmentExaminationStatus.Locked,
        ExaminationStatus.Unlocked => AssessmentExaminationStatus.Unlocked,
        ExaminationStatus.InAttempt => AssessmentExaminationStatus.InAttempt,
        ExaminationStatus.Passed => AssessmentExaminationStatus.Passed,
        ExaminationStatus.Exhausted => AssessmentExaminationStatus.Exhausted,
        _ => throw new InvalidOperationException($"Examination status {status} has no counterpart on the wire."),
    };

    private static AssessmentQuestionType ToType(TestQuestionType type) => type switch
    {
        TestQuestionType.SingleChoice => AssessmentQuestionType.SingleChoice,
        TestQuestionType.MultipleChoice => AssessmentQuestionType.MultipleChoice,
        _ => throw new InvalidOperationException($"Question type {type} has no counterpart on the wire."),
    };
}

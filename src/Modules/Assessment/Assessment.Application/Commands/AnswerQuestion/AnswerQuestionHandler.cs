using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.ReadModels;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.Commands.AnswerQuestion;

/// <summary>
/// Records the learner's answer to a question of the open attempt of their own examination; another person's
/// examination is not found, like an unknown one. The examination refuses an answer by its own rules (no open attempt,
/// a question outside it, an option the question does not offer, a second option to a single choice question), given
/// the version's questions from Assessment's copy, which it does not keep (#696). A refused answer stores nothing, and
/// one that lost the append race answers assessment.examination-changed.
/// </summary>
public sealed class AnswerQuestionHandler(
    IAssessmentAggregateStore store,
    ITestDefinitionCopies copies,
    IAssessmentUnitOfWork unitOfWork,
    TimeProvider time)
    : ICommandHandler<AnswerQuestion, Result<Unit, ApiError>>
{
    public async Task<Result<Unit, ApiError>> HandleAsync(
        AnswerQuestion command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        var loaded = await store.LoadAsync<Examination>(command.Examination, cancellationToken);
        if (!loaded.HasValue || loaded.Value.Learner != command.Learner)
        {
            return Failure(ExaminationFailures.NotFound(command.Examination.Value));
        }

        var examination = loaded.Value;
        var copy = await copies.FindAsync(examination.CourseVersion, cancellationToken);
        IReadOnlyCollection<AnswerableQuestion> questions = copy.HasValue ? [.. copy.Value.Questions.Select(Answerable)] : [];
        var answered = examination.Answer(
            command.Question,
            command.Chosen,
            questions,
            Timestamp.From(time.GetUtcNow()));
        if (answered.IsFailure) return Failure(ExaminationFailures.From(answered.Error));

        await store.SaveAsync(examination, cancellationToken);
        var saved = await unitOfWork.TryCommitAsync(cancellationToken);
        if (saved.IsFailure) return Failure(ExaminationFailures.LostRace(saved.Error, command.Examination.Value));

        return Success(Unit.Value);
    }

    private static AnswerableQuestion Answerable(TestQuestionCopy question) =>
        new(
            QuestionVersionId.From(question.QuestionId),
            question.Type switch
            {
                TestQuestionType.SingleChoice => QuestionChoice.SingleChoice,
                TestQuestionType.MultipleChoice => QuestionChoice.MultipleChoice,
                _ => throw new InvalidOperationException($"The copied question {question.QuestionId} has the unknown type {question.Type}."),
            },
            [.. question.Options.Select(option => AnswerOptionId.From(option.OptionId))]);
}

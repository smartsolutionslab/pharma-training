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
    : ICommandHandler<AnswerQuestion, Result<Unit>>
{
    public async Task<Result<Unit>> HandleAsync(
        AnswerQuestion command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        var loaded = await store.LoadAsync<Examination>(command.Examination, cancellationToken);
        if (loaded is not { } examination || examination.Learner != command.Learner)
        {
            return ExaminationFailures.NotFound(command.Examination.Value);
        }

        var copy = await copies.FindAsync(examination.CourseVersion, cancellationToken);
        IReadOnlyCollection<AnswerableQuestion> questions = copy is null ? [] : [.. copy.Questions.Select(Answerable)];
        var answered = examination.Answer(
            command.Question,
            command.Chosen,
            questions,
            Timestamp.From(time.GetUtcNow()));
        if (answered is ExaminationError refusal) return ExaminationFailures.From(refusal);

        await store.SaveAsync(examination, cancellationToken);
        var saved = await unitOfWork.TryCommitAsync(cancellationToken);
        if (saved is LostRace race) return ExaminationFailures.LostRace(race, command.Examination.Value);

        return Unit.Value;
    }

    private static AnswerableQuestion Answerable(TestQuestionCopy question) =>
        new(
            QuestionVersionIdentifier.From(question.QuestionId),
            question.Type switch
            {
                TestQuestionType.SingleChoice => QuestionChoice.SingleChoice,
                TestQuestionType.MultipleChoice => QuestionChoice.MultipleChoice,
                _ => throw new InvalidOperationException($"The copied question {question.QuestionId} has the unknown type {question.Type}."),
            },
            [.. question.Options.Select(option => AnswerOptionIdentifier.From(option.OptionId))]);
}

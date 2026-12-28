using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.Commands.StartAttempt;

/// <summary>
/// Starts an attempt at the learner's own examination, its questions in the order derived from the new attempt's id
/// (ADR 0022). Another person's examination is not found, like an unknown one. The version's test definition must
/// have arrived (ADR 0012). A start that lost the append race answers assessment.examination-changed and stores nothing.
/// </summary>
public sealed class StartAttemptHandler(
    IAssessmentAggregateStore store,
    ITestDefinitionCopies copies,
    IAssessmentUnitOfWork unitOfWork,
    TimeProvider time)
    : ICommandHandler<StartAttempt, Result<AttemptIdentifier>>
{
    public async Task<Result<AttemptIdentifier>> HandleAsync(
        StartAttempt command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        var loaded = await store.LoadAsync<Examination>(command.Examination, cancellationToken);
        if (loaded is not { } examination || examination.Learner != command.Learner)
        {
            return ExaminationFailures.NotFound(command.Examination.Value);
        }

        var found = await copies.FindAsync(examination.CourseVersion, cancellationToken);
        if (found is not { } copy) return ExaminationFailures.TestDefinitionMissing(examination.CourseVersion.Value);

        var attempt = AttemptIdentifier.New();
        var order = AttemptShuffle.Questions(
            attempt,
            copy.Questions.Select(question => QuestionVersionIdentifier.From(question.QuestionId)));
        var started = examination.StartAttempt(attempt, order, Timestamp.From(time.GetUtcNow()));
        if (started is ExaminationError refusal) return ExaminationFailures.From(refusal);

        await store.SaveAsync(examination, cancellationToken);
        var saved = await unitOfWork.TryCommitAsync(cancellationToken);
        if (saved is LostRace race) return ExaminationFailures.LostRace(race, command.Examination.Value);

        return attempt;
    }
}

using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.AddQuestion;

public sealed class AddQuestionHandler(
    ICourseVersionStore versions,
    IEditorialUnitOfWork unitOfWork)
    : ICommandHandler<AddQuestion, Result<Guid, ApiError>>
{
    public async Task<Result<Guid, ApiError>> HandleAsync(
        AddQuestion command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        // The version refuses a question about a chapter it does not hold, after checking that it is a draft.
        var added = await versions.ChangeAsync(
            unitOfWork,
            command.Version,
            version => version
                .AddQuestion(QuestionId.New(), command.Draft, AnswerOptionId.New)
                .MapError(error => CourseVersionFailures.From(error)),
            cancellationToken);
        if (added.IsFailure) return Failure(added.Error);

        return Success(added.Value.Value);
    }
}

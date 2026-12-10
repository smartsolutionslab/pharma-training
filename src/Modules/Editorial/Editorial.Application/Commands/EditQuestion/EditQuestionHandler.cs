using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.EditQuestion;

public sealed class EditQuestionHandler(
    ICourseVersionStore versions,
    IEditorialUnitOfWork unitOfWork)
    : ICommandHandler<EditQuestion, Result<Unit, ApiError>>
{
    public async Task<Result<Unit, ApiError>> HandleAsync(
        EditQuestion command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        // The version refuses a chapter it does not hold, after checking that it is a draft and holds the question.
        return await versions.ChangeAsync(
            unitOfWork,
            command.Version,
            version => version
                .EditQuestion(command.Question, command.Draft, command.Editor, AnswerOptionId.New)
                .MapError(error => CourseVersionFailures.From(error)),
            cancellationToken);
    }
}

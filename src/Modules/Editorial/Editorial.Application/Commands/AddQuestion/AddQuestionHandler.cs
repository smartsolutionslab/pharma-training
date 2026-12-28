using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.AddQuestion;

public sealed class AddQuestionHandler(
    ICourseVersionStore versions,
    IEditorialUnitOfWork unitOfWork)
    : ICommandHandler<AddQuestion, Result<QuestionIdentifier>>
{
    public async Task<Result<QuestionIdentifier>> HandleAsync(
        AddQuestion command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        // The version refuses a question about a chapter it does not hold, after checking that it is a draft.
        var added = await versions.ChangeAsync(
            unitOfWork,
            command.Version,
            version => version
                .AddQuestion(QuestionIdentifier.New(), command.Draft, AnswerOptionIdentifier.New)
                .WithApiErrors(),
            cancellationToken);
        return added switch
        {
            ApiError error => error,
            QuestionIdentifier question => question,
        };
    }
}

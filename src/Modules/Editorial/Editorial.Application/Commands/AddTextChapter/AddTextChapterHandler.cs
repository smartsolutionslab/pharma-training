using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.AddTextChapter;

public sealed class AddTextChapterHandler(
    ICourseVersionStore versions,
    IEditorialUnitOfWork unitOfWork)
    : ICommandHandler<AddTextChapter, Result<Guid, ApiError>>
{
    public async Task<Result<Guid, ApiError>> HandleAsync(
        AddTextChapter command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        var added = await versions.ChangeAsync(
            unitOfWork,
            command.Version,
            version => version
                .AddChapter(Chapter.OfText(ChapterId.New(), command.Title, command.Text))
                .MapError(error => CourseVersionFailures.From(error)),
            cancellationToken);
        if (added.IsFailure) return Failure(added.Error);

        return Success(added.Value.Value);
    }
}

using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.AddTextChapter;

public sealed class AddTextChapterHandler(
    ICourseVersionStore versions,
    IEditorialUnitOfWork unitOfWork)
    : ICommandHandler<AddTextChapter, Result<ChapterIdentifier>>
{
    public async Task<Result<ChapterIdentifier>> HandleAsync(
        AddTextChapter command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        var added = await versions.ChangeAsync(
            unitOfWork,
            command.Version,
            version => version
                .AddChapter(Chapter.OfText(ChapterIdentifier.New(), command.Title, command.Text))
                .WithApiErrors(),
            cancellationToken);
        return added switch
        {
            ApiError error => error,
            ChapterIdentifier chapter => chapter,
        };
    }
}

using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.PdfText;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.AddFileChapter;

public sealed class AddFileChapterHandler(
    ICourseVersionStore versions,
    IEditorialUnitOfWork unitOfWork,
    IStoredBlobs blobs,
    IPdfTextExtractor extractor)
    : ICommandHandler<AddFileChapter, Result<Guid, ApiError>>
{
    public async Task<Result<Guid, ApiError>> HandleAsync(
        AddFileChapter command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();
        FileChapters.EnsureContentMatchesKind(command.Kind, command.Duration);

        return await versions.ChangeAsync(
            unitOfWork,
            command.Version,
            version => AddAsync(version, command, cancellationToken),
            cancellationToken);
    }

    private async Task<Result<Guid, ApiError>> AddAsync(
        CourseVersion version,
        AddFileChapter command,
        CancellationToken cancellationToken)
    {
        // The version is checked before the storage is asked: a version that takes no chapter, or a file another chapter
        // of it already holds, needs no look at a blob.
        var chapter = ChapterId.New();
        var accepts = version.AcceptsFile(chapter, command.File);
        if (accepts is DomainError error) return CourseVersionFailures.From(error);

        var accepted = await ChapterUploads.AcceptAsync(
            blobs,
            command.File,
            command.Version,
            command.Kind,
            cancellationToken);
        if (accepted is ApiError acceptedError) return acceptedError;

        // A PDF's text is read now, from the file just accepted, and saved with the chapter (ADR 0008 D11).
        PdfChapterText? text = null;
        if (command.Kind == ChapterKind.Pdf)
        {
            var extracted = await PdfChapterTexts.ExtractAsync(blobs, extractor, accepted.Value, cancellationToken);
            if (extracted is ApiError extractedError) return extractedError;

            text = extracted.Value;
        }

        var changed = version.AddChapter(FileChapters.Of(
            chapter,
            command.Title,
            command.File,
            command.Duration,
            text));
        if (changed is DomainError changedError) return CourseVersionFailures.From(changedError);

        return changed.Value.Value;
    }
}

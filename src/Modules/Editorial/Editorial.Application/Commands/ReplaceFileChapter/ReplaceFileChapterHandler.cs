using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.PdfText;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.ReplaceFileChapter;

public sealed class ReplaceFileChapterHandler(
    ICourseVersionStore versions,
    IEditorialUnitOfWork unitOfWork,
    IStoredBlobs blobs,
    IPdfTextExtractor extractor)
    : ICommandHandler<ReplaceFileChapter, Result<Unit, ApiError>>
{
    public async Task<Result<Unit, ApiError>> HandleAsync(
        ReplaceFileChapter command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();
        FileChapters.EnsureContentMatchesKind(command.Kind, command.Duration);

        return await versions.ChangeAsync(
            unitOfWork,
            command.Version,
            version => ReplaceAsync(version, command, cancellationToken),
            cancellationToken);
    }

    private async Task<Result<Unit, ApiError>> ReplaceAsync(
        CourseVersion version,
        ReplaceFileChapter command,
        CancellationToken cancellationToken)
    {
        // The version and the chapter are checked before the storage is asked, in the order ReplaceChapter checks them:
        // a version that is no draft, then a chapter it does not hold.
        var accepts = version.AcceptsUploads();
        if (accepts is DomainError acceptsError) return CourseVersionFailures.From(acceptsError);

        if (version.Chapters.SingleOrDefault(chapter => chapter.Id == command.Chapter) is not { } current)
        {
            return CourseVersionFailures.From(CourseVersionErrors.ChapterNotFound(
                command.Version,
                command.Chapter));
        }

        // A chapter that keeps its file of the same kind needs no new upload: a chapter copied into this version names
        // its file under the version it was copied from, and that file was checked when it was first recorded.
        // It keeps its extraction too: a chapter recorded before extraction existed keeps having none to draft from.
        var keepsItsFile = current.Kind == command.Kind && current.File == command.File;
        var text = command.Kind == ChapterKind.Pdf && keepsItsFile
            ? new PdfChapterText(current.Extraction ?? PdfTextExtraction.NoText, current.ExtractedText)
            : null;
        if (!keepsItsFile)
        {
            // A file another chapter of the version holds is in use before the storage is asked about it.
            var free = version.AcceptsFile(command.Chapter, command.File);
            if (free is DomainError freeError) return CourseVersionFailures.From(freeError);

            var accepted = await ChapterUploads.AcceptAsync(
                blobs,
                command.File,
                command.Version,
                command.Kind,
                cancellationToken);
            if (accepted is ApiError acceptedError) return acceptedError;

            // A new PDF's text is read now, from the file just accepted, and saved with the chapter (ADR 0008 D11).
            if (command.Kind == ChapterKind.Pdf)
            {
                var extracted = await PdfChapterTexts.ExtractAsync(blobs, extractor, accepted.Value, cancellationToken);
                if (extracted is ApiError extractedError) return extractedError;

                text = extracted.Value;
            }
        }

        return version
            .ReplaceChapter(
                FileChapters.Of(command.Chapter, command.Title, command.File, command.Duration, text),
                command.Editor)
            .MapError(error => CourseVersionFailures.From(error));
    }
}

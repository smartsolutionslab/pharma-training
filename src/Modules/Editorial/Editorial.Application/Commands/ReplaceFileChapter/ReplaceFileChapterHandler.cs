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
    : ICommandHandler<ReplaceFileChapter, Result<Unit>>
{
    public async Task<Result<Unit>> HandleAsync(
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

    private async Task<Result<Unit>> ReplaceAsync(
        CourseVersion version,
        ReplaceFileChapter command,
        CancellationToken cancellationToken)
    {
        // The version and the chapter are checked before the storage is asked, in the order ReplaceChapter checks them:
        // a version that is no draft, then a chapter it does not hold.
        if (version.AcceptsUploads().WithApiErrors() is ApiError refused) return refused;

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
        if (keepsItsFile)
        {
            var kept = command.Kind == ChapterKind.Pdf
                ? new PdfChapterText(current.Extraction ?? PdfTextExtraction.NoText, current.ExtractedText)
                : null;
            return Replace(version, command, kept);
        }

        // A file another chapter of the version holds is in use before the storage is asked about it.
        if (version.AcceptsFile(command.Chapter, command.File).WithApiErrors() is ApiError inUse) return inUse;

        var accepted = await ChapterUploads.AcceptAsync(
            blobs,
            command.File,
            command.Version,
            command.Kind,
            cancellationToken);
        return accepted switch
        {
            ApiError error => error,
            StoredBlob file => await ReplaceAcceptedAsync(version, command, file, cancellationToken),
        };
    }

    private async Task<Result<Unit>> ReplaceAcceptedAsync(
        CourseVersion version,
        ReplaceFileChapter command,
        StoredBlob file,
        CancellationToken cancellationToken)
    {
        if (command.Kind != ChapterKind.Pdf) return Replace(version, command, text: null);

        // A new PDF's text is read now, from the file just accepted, and saved with the chapter (ADR 0008 D11).
        return await PdfChapterTexts.ExtractAsync(blobs, extractor, file, cancellationToken) switch
        {
            ApiError error => error,
            PdfChapterText text => Replace(version, command, text),
        };
    }

    private static Result<Unit> Replace(
        CourseVersion version,
        ReplaceFileChapter command,
        PdfChapterText? text)
    {
        var chapter = FileChapters.Of(command.Chapter, command.Title, command.File, command.Duration, text);
        return version.ReplaceChapter(chapter, command.Editor).WithApiErrors();
    }
}

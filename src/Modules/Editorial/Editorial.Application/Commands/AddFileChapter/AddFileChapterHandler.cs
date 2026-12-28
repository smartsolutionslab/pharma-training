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
    : ICommandHandler<AddFileChapter, Result<ChapterIdentifier>>
{
    public async Task<Result<ChapterIdentifier>> HandleAsync(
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

    private async Task<Result<ChapterIdentifier>> AddAsync(
        CourseVersion version,
        AddFileChapter command,
        CancellationToken cancellationToken)
    {
        // The version is checked before the storage is asked: a version that takes no chapter, or a file another chapter
        // of it already holds, needs no look at a blob.
        var chapter = ChapterIdentifier.New();
        if (version.AcceptsFile(chapter, command.File).WithApiErrors() is ApiError refused) return refused;

        var accepted = await ChapterUploads.AcceptAsync(
            blobs,
            command.File,
            command.Version,
            command.Kind,
            cancellationToken);
        return accepted switch
        {
            ApiError error => error,
            StoredBlob file => await AddAcceptedAsync(version, command, chapter, file, cancellationToken),
        };
    }

    private async Task<Result<ChapterIdentifier>> AddAcceptedAsync(
        CourseVersion version,
        AddFileChapter command,
        ChapterIdentifier chapter,
        StoredBlob file,
        CancellationToken cancellationToken)
    {
        if (command.Kind != ChapterKind.Pdf) return Add(version, command, chapter, text: null);

        // A PDF's text is read now, from the file just accepted, and saved with the chapter (ADR 0008 D11).
        return await PdfChapterTexts.ExtractAsync(blobs, extractor, file, cancellationToken) switch
        {
            ApiError error => error,
            PdfChapterText text => Add(version, command, chapter, text),
        };
    }

    private static Result<ChapterIdentifier> Add(
        CourseVersion version,
        AddFileChapter command,
        ChapterIdentifier chapter,
        PdfChapterText? text) =>
        version.AddChapter(FileChapters.Of(chapter, command.Title, command.File, command.Duration, text)) switch
        {
            DomainError refusal => CourseVersionFailures.From(refusal),
            ChapterIdentifier added => added,
        };
}

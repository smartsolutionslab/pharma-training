namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.PdfText;

/// <summary>
/// Reads the text of a PDF's pages when a PDF chapter is recorded (ADR 0008 D11): pure work over the bytes, which the
/// module reads from its storage itself. A PDF that cannot be read, or is not read within its deadline, is no error but
/// a PDF without text. While every reader is busy, the PDF is refused for now (#316). The PDF's bytes are read only once a
/// reader is free, so a PDF waiting for one holds none of its up to 50 MiB in memory, and one refused never read any (#682).
/// </summary>
public interface IPdfTextExtractor
{
    /// <summary>
    /// The page text of the PDF <paramref name="read"/> answers, and whether it was whole, cut at a limit or not found; or
    /// <see cref="PdfReadersBusy"/> when no reader was free in time, without calling <paramref name="read"/>. It is called
    /// once a reader is held; when it answers nothing to read, the PDF is answered as no text, without being parsed.
    /// Cancellation propagates.
    /// </summary>
    Task<Result<PdfChapterText, PdfReadersBusy>> ExtractAsync(
        Func<CancellationToken, Task<Option<ReadOnlyMemory<byte>>>> read,
        CancellationToken cancellationToken);
}

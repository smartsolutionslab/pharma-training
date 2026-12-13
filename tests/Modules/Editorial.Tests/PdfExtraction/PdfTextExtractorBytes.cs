using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.PdfText;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.PdfExtraction;

/// <summary>Hands an extractor a PDF the test already holds, read the moment a reader is free.</summary>
internal static class PdfTextExtractorBytes
{
    extension(IPdfTextExtractor extractor)
    {
        public Task<Result<PdfChapterText, PdfReadersBusy>> ExtractAsync(
            ReadOnlyMemory<byte> pdf,
            CancellationToken cancellationToken) =>
            extractor.ExtractAsync(_ => Task.FromResult(Option<ReadOnlyMemory<byte>>.Some(pdf)), cancellationToken);
    }
}

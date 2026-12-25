using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.PdfText;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Infrastructure.PdfText;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.PdfExtraction;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;

/// <summary>
/// How a recorded PDF's bytes reach the extractor (#157): the whole blob, read as the version its lookup found, and
/// refused as not accepted when fewer bytes come back than that version had, since another upload replaced it. An
/// extractor whose readers are all busy refuses it for now, to retry later (#316).
/// </summary>
public class PdfChapterTextsTests
{
    private static readonly CourseVersionId Version = CourseVersionId.New();

    private readonly InMemoryStoredBlobs blobs = new();

    [Fact]
    public async Task The_whole_blob_is_read_and_the_extractors_outcome_answered()
    {
        var file = AddFileChapterTests.IssuedName(Version, ".pdf");
        byte[] content = [.. InMemoryStoredBlobs.PdfStart, .. "3 0 obj << /Type /Page >> endobj\n%%EOF\n"u8];
        blobs.Upload(file, "application/pdf", content.Length, content: content);
        var outcome = FakePdfTextExtractor.Complete("Zytostatika werden getrennt von anderen Arzneimitteln gelagert.");
        var reads = new FakePdfTextExtractor(outcome);

        var extracted = await PdfChapterTexts.ExtractAsync(
            blobs,
            reads,
            blobs.Current(file),
            TestContext.Current.CancellationToken);

        (extracted is PdfChapterText).ShouldBeTrue(extracted.IsFailure ? extracted.Error.Code : string.Empty);
        extracted.Value.ShouldBe(outcome);
        blobs.ReadCounts.ShouldBe([content.Length], "one read of exactly the blob's length");
        reads.Read.ShouldHaveSingleItem().ShouldBe(content);
    }

    [Fact]
    public async Task A_blob_replaced_since_it_was_found_is_not_accepted_and_never_reaches_the_extractor()
    {
        var file = AddFileChapterTests.IssuedName(Version, ".pdf");
        blobs.Upload(file, "application/pdf", 1024);
        var found = blobs.Current(file);
        blobs.Upload(file, "application/pdf", 1024);
        var reads = new FakePdfTextExtractor(FakePdfTextExtractor.Complete("Zytostatika werden getrennt von anderen Arzneimitteln gelagert."));

        var extracted = await PdfChapterTexts.ExtractAsync(blobs, reads, found, TestContext.Current.CancellationToken);

        (extracted is ApiError).ShouldBeTrue();
        extracted.Error.Code.ShouldBe("editorial.upload-not-accepted");
        extracted.Error.Status.ShouldBe(HttpStatusCode.BadRequest);
        reads.Read.ShouldBeEmpty();
    }

    /// <summary>
    /// #682: a PDF is read into memory only once a reader's slot is held. With every slot taken, a waiting upload holds
    /// none of its up to 50 MiB while it waits, and none at all once it is refused as busy.
    /// </summary>
    [Fact]
    public async Task A_pdf_waiting_for_a_busy_reader_is_not_read_into_memory()
    {
        using var parser = new BlockingPdfTextParser(honoursCancellation: true);
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 9, 9, 0, 0, TimeSpan.Zero));
        using var extractor = new BoundedPdfTextExtractor(
            parser,
            PdfTextLimits.Of(1, TimeSpan.FromSeconds(30)),
            time,
            NullLogger<BoundedPdfTextExtractor>.Instance);
        var holding = AddFileChapterTests.IssuedName(Version, ".pdf");
        blobs.Upload(holding, "application/pdf", 512);
        var waiting = AddFileChapterTests.IssuedName(Version, ".pdf");
        blobs.Upload(waiting, "application/pdf", 1024);

        var held = PdfChapterTexts.ExtractAsync(
            blobs,
            extractor,
            blobs.Current(holding),
            TestContext.Current.CancellationToken);
        await parser.Started(0);
        var refused = PdfChapterTexts.ExtractAsync(
            blobs,
            extractor,
            blobs.Current(waiting),
            TestContext.Current.CancellationToken);
        blobs.ReadCounts.ShouldBe([512], "the waiting PDF is not read while it waits for a slot");
        time.Advance(BoundedPdfTextExtractor.SlotWait);

        (await refused).Error.Code.ShouldBe("editorial.pdf-readers-busy");
        blobs.ReadCounts.ShouldBe([512], "a PDF refused as busy was never read");
        parser.Finish(0, BlockingPdfTextParser.Answer);
        (await held).Value.ShouldBe(BlockingPdfTextParser.Answer);
    }

    [Fact]
    public async Task A_scan_is_answered_as_no_text_not_refused()
    {
        var file = AddFileChapterTests.IssuedName(Version, ".pdf");
        blobs.Upload(file, "application/pdf", 512);

        var extracted = await PdfChapterTexts.ExtractAsync(
            blobs,
            new FakePdfTextExtractor(FakePdfTextExtractor.NoText),
            blobs.Current(file),
            TestContext.Current.CancellationToken);

        (extracted is PdfChapterText).ShouldBeTrue(extracted.IsFailure ? extracted.Error.Code : string.Empty);
        extracted.Value.Extraction.ShouldBe(PdfTextExtraction.NoText);
        extracted.Value.Text.ShouldBeNull();
    }

    [Fact]
    public async Task Busy_pdf_readers_refuse_the_pdf_with_429_retry_later_and_its_instant()
    {
        var file = AddFileChapterTests.IssuedName(Version, ".pdf");
        blobs.Upload(file, "application/pdf", 512);
        var retryAt = new DateTimeOffset(2026, 11, 24, 9, 0, 5, TimeSpan.Zero);
        var busy = FakePdfTextExtractor.Busy(retryAt);

        var extracted = await PdfChapterTexts.ExtractAsync(
            blobs,
            busy,
            blobs.Current(file),
            TestContext.Current.CancellationToken);

        (extracted is ApiError).ShouldBeTrue("busy readers refuse the PDF for now");
        extracted.Error.Code.ShouldBe("editorial.pdf-readers-busy");
        extracted.Error.Status.ShouldBe(HttpStatusCode.TooManyRequests);
        extracted.Error.ShouldBeOfType<RetryLaterFailure>().RetryAt.ShouldBe(retryAt);
        busy.Read.ShouldBeEmpty("a PDF refused as busy is never read (#682)");
        blobs.ReadCounts.ShouldBeEmpty();
    }
}

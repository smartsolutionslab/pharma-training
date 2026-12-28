using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.RepublishCourseVersions;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using static SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions.CourseVersionBuilder;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;

public class MappingsTests
{
    public static TheoryData<CourseVersionStatus> Statuses
    {
        get
        {
            var data = new TheoryData<CourseVersionStatus>();
            foreach (var status in Enum.GetValues<CourseVersionStatus>())
            {
                data.Add(status);
            }

            return data;
        }
    }

    public static TheoryData<ChapterKind> Kinds
    {
        get
        {
            var data = new TheoryData<ChapterKind>();
            foreach (var kind in Enum.GetValues<ChapterKind>())
            {
                data.Add(kind);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Statuses))]
    public void A_status_travels_under_its_own_name_to_the_dto_and_back(CourseVersionStatus status)
    {
        var dto = status.ToDto();

        dto.ToString().ShouldBe(status.ToString());
        dto.ToDomain().ShouldBe(status);
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void A_chapter_kind_travels_under_its_own_name_to_the_dto(ChapterKind kind) =>
        kind.ToDto().ToString().ShouldBe(kind.ToString());

    [Theory]
    [MemberData(nameof(Kinds))]
    public void A_chapter_kind_travels_under_its_own_name_in_the_integration_events(ChapterKind kind) =>
        kind.ToV1().ToString().ShouldBe(kind.ToString());

    [Fact]
    public void An_undefined_chapter_kind_is_a_bug_in_the_integration_events() =>
        Should.Throw<System.Diagnostics.UnreachableException>(() => ((ChapterKind)99).ToV1());

    [Fact]
    public void An_undefined_status_or_kind_is_a_bug()
    {
        Should.Throw<System.Diagnostics.UnreachableException>(() => ((CourseVersionStatus)99).ToDto());
        Should.Throw<System.Diagnostics.UnreachableException>(() => ((EditorialCourseVersionStatus)99).ToDomain());
        Should.Throw<System.Diagnostics.UnreachableException>(() => ((ChapterKind)99).ToDto());
    }

    [Fact]
    public void A_version_is_summed_up_without_its_chapters()
    {
        var version = Published(out _);

        var expected = new EditorialCourseVersionSummaryDto(
            version.Id.Value,
            version.Course.Value,
            1,
            "Hygiene 2027",
            EditorialCourseVersionStatus.Published);
        version.ToSummaryDto().ShouldBe(expected);
    }

    [Fact]
    public void A_chapter_carries_its_text_or_its_file_and_a_videos_duration_in_the_dto()
    {
        var version = DraftWithChapter(out var first);
        var pdf = ChapterIdentifier.New();
        var video = ChapterIdentifier.New();
        (version.AddChapter(Chapter.OfPdf(
            pdf,
            ChapterTitle.From("Hygieneplan"),
            BlobReference.From("courses/plan.pdf"),
            PdfTextExtraction.NoText,
            null)) is ChapterIdentifier).ShouldBeTrue();
        (version.AddChapter(Chapter.OfVideo(
            video,
            ChapterTitle.From("Vorführung"),
            BlobReference.From("courses/demo.mp4"),
            VideoDuration.From(90))) is ChapterIdentifier).ShouldBeTrue();

        var dto = version.ToDto();

        IReadOnlyList<EditorialChapterDto> expected =
        [
            new EditorialChapterDto(
                first.Value,
                1,
                "Händehygiene",
                EditorialChapterKind.Text,
                "Hände vor und nach …",
                null,
                null,
                null),
            new EditorialChapterDto(
                pdf.Value,
                2,
                "Hygieneplan",
                EditorialChapterKind.Pdf,
                null,
                "courses/plan.pdf",
                null,
                EditorialPdfText.NoText),
            new EditorialChapterDto(
                video.Value,
                3,
                "Vorführung",
                EditorialChapterKind.Video,
                null,
                "courses/demo.mp4",
                90,
                null),
        ];
        dto.Chapters.ShouldBe(expected);
    }

    /// <summary>
    /// A PDF chapter says whether it has text to draft from (#157); a PDF recorded before extraction existed reads as
    /// without text. Text and video chapters have no such state.
    /// </summary>
    [Fact]
    public void A_pdf_chapter_carries_whether_its_text_was_extracted_and_other_chapters_carry_none()
    {
        var version = TestDrafting.TestDraftVersions.WithChapters(1, "TPRNLV", out _);

        var dto = version.ToDto();

        dto.Chapters.Select(chapter => chapter.PdfText).ShouldBe(
            [null, EditorialPdfText.Complete, EditorialPdfText.Truncated, EditorialPdfText.NoText, EditorialPdfText.NoText, null]);
        dto.Chapters.Select(chapter => chapter.Text).ShouldBe(
            [TestDrafting.TestDraftVersions.TextOf('T', 1), null, null, null, null, null],
            "a PDF's extracted text is not the chapter's Markdown and is not sent to the page");
    }

    /// <summary>Each count lands in its own field: the five differ, so a swap shows.</summary>
    [Fact]
    public void Republished_events_map_to_a_dto_with_their_five_counts()
    {
        var sent = new RepublishedEvents(
            EventCount.From(5),
            EventCount.From(4),
            EventCount.From(3),
            EventCount.From(2),
            EventCount.From(1));

        var dto = sent.ToDto();

        dto.ShouldBe(new EditorialRepublishedEventsDto(5, 4, 3, 2, 1));
        dto.CourseVersions.ShouldBe(5);
        dto.TestDefinitions.ShouldBe(4);
        dto.FileReleases.ShouldBe(3);
        dto.Retirements.ShouldBe(2);
        dto.ThumbnailReleases.ShouldBe(1);
    }
}

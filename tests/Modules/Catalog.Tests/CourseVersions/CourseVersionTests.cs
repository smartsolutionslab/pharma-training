using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Tests.CourseVersions;

/// <summary>
/// #728: a course version Editorial published, as Catalog's aggregate: created once with its chapters, never changed,
/// raising nothing (docs/adr/0033). Its chapters are its own, each once, and only it reaches them.
/// </summary>
public class CourseVersionTests
{
    private static readonly CourseVersionIdentifier Id = CourseVersionIdentifier.From(Guid.CreateVersion7());

    private static readonly CourseIdentifier Course = CourseIdentifier.From(Guid.CreateVersion7());

    [Fact]
    public void A_published_version_holds_what_it_was_given()
    {
        var text = Chapter(
            Id,
            1,
            ChapterKind.Text);
        var video = Chapter(
            Id,
            2,
            ChapterKind.Video);

        var version = Published(
            Id,
            CourseDescription.From("Hygiene in der Apotheke."),
            [text, video]);

        version.Id.ShouldBe(Id);
        version.CourseId.ShouldBe(Course);
        version.VersionNumber.ShouldBe(VersionNumber.From(2));
        version.Title.ShouldBe(CourseTitle.From("Hygiene"));
        version.ValidityMonths.ShouldBe(ValidityMonths.From(24));
        version.Description.ShouldBe(CourseDescription.From("Hygiene in der Apotheke."));
        version.Chapters.ShouldBe([text, video]);
    }

    [Fact]
    public void A_version_published_without_a_description_or_chapters_has_neither()
    {
        var version = Published(
            Id,
            null,
            []);

        version.Description.ShouldBeNull();
        version.Chapters.ShouldBeEmpty();
    }

    [Fact]
    public void A_published_chapter_holds_what_it_was_given()
    {
        var chapterId = ChapterIdentifier.From(Guid.CreateVersion7());

        var chapter = CourseChapter.Of(
            Id,
            chapterId,
            ChapterPosition.From(3),
            ChapterTitle.From("Händedesinfektion"),
            ChapterKind.Video,
            VideoDuration.From(90),
            ChapterText.From("# Hände"),
            ChapterFile.From("course-versions/files/hygiene.mp4"));

        chapter.Id.ShouldBe(chapterId);
        chapter.CourseVersionId.ShouldBe(Id);
        chapter.Position.ShouldBe(ChapterPosition.From(3));
        chapter.Title.ShouldBe(ChapterTitle.From("Händedesinfektion"));
        chapter.Kind.ShouldBe(ChapterKind.Video);
        chapter.VideoDurationSeconds.ShouldBe(VideoDuration.From(90));
        chapter.Text.ShouldBe(ChapterText.From("# Hände"));
        chapter.File.ShouldBe(ChapterFile.From("course-versions/files/hygiene.mp4"));
    }

    [Fact]
    public void A_chapter_without_a_duration_text_or_file_has_none()
    {
        var chapter = CourseChapter.Of(
            Id,
            ChapterIdentifier.From(Guid.CreateVersion7()),
            ChapterPosition.From(1),
            ChapterTitle.From("Hygieneplan"),
            ChapterKind.Pdf,
            null,
            null,
            null);

        chapter.VideoDurationSeconds.ShouldBeNull();
        chapter.Text.ShouldBeNull();
        chapter.File.ShouldBeNull();
    }

    [Fact]
    public void A_versions_chapters_are_read_only_even_through_a_cast()
    {
        var version = Published(
            Id,
            null,
            [Chapter(
                Id,
                1,
                ChapterKind.Text)]);

        version.Chapters.ShouldNotBeOfType<List<CourseChapter>>();
        var collection = version.Chapters as ICollection<CourseChapter>;
        (collection?.IsReadOnly ?? true).ShouldBeTrue();
        if (collection is not null)
        {
            Should.Throw<NotSupportedException>(() => collection.Clear());
        }

        version.Chapters.Count.ShouldBe(1);
    }

    [Fact]
    public void A_chapter_of_another_version_is_refused()
    {
        var other = CourseVersionIdentifier.From(Guid.CreateVersion7());
        var chapter = Chapter(
            other,
            1,
            ChapterKind.Text);

        Should.Throw<GuardException>(() => Published(
            Id,
            null,
            [chapter]));
    }

    [Fact]
    public void A_chapter_given_twice_is_refused()
    {
        var chapterId = ChapterIdentifier.From(Guid.CreateVersion7());
        var first = CourseChapter.Of(
            Id,
            chapterId,
            ChapterPosition.From(1),
            ChapterTitle.From("Hände"),
            ChapterKind.Text,
            null,
            ChapterText.From("Vor jedem Kontakt."),
            null);
        var again = CourseChapter.Of(
            Id,
            chapterId,
            ChapterPosition.From(2),
            ChapterTitle.From("Flächen"),
            ChapterKind.Text,
            null,
            ChapterText.From("Täglich."),
            null);

        Should.Throw<GuardException>(() => Published(
            Id,
            null,
            [first, again]));
    }

    [Fact]
    public void A_published_version_raises_nothing()
    {
        var version = Published(
            Id,
            null,
            [Chapter(
                Id,
                1,
                ChapterKind.Text)]);

        version.DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void A_version_keeps_the_longest_description_editorial_allows() =>
        CourseVersion.DescriptionMaxLength.ShouldBe(CourseDescription.MaxLength);

    private static CourseVersion Published(
        CourseVersionIdentifier id,
        CourseDescription? description,
        IReadOnlyList<CourseChapter> chapters) =>
        CourseVersion.Published(
            id,
            Course,
            VersionNumber.From(2),
            CourseTitle.From("Hygiene"),
            ValidityMonths.From(24),
            description,
            chapters);

    private static CourseChapter Chapter(
        CourseVersionIdentifier version,
        int position,
        ChapterKind kind) =>
        CourseChapter.Of(
            version,
            ChapterIdentifier.From(Guid.CreateVersion7()),
            ChapterPosition.From(position),
            ChapterTitle.From($"Kapitel {position}"),
            kind,
            null,
            null,
            null);
}

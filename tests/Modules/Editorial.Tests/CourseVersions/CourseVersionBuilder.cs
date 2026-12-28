using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;

/// <summary>Course versions in each state, reached through the aggregate's own methods, never by setting a status.</summary>
internal static class CourseVersionBuilder
{
    public static readonly Timestamp Now = Timestamp.From(new DateTimeOffset(2027, 3, 1, 9, 0, 0, TimeSpan.Zero));
    public static readonly PersonIdentifier Author = PersonIdentifier.From(Guid.CreateVersion7());
    public static readonly PersonIdentifier Reviewer = PersonIdentifier.From(Guid.CreateVersion7());
    public static readonly PersonIdentifier Approver = PersonIdentifier.From(Guid.CreateVersion7());

    // The display names each person's token carries (#205). Not "ReviewerName": the type of that name is imported too.
    public static readonly ReviewerName AuthorsName = ReviewerName.From("Erika Editor");
    public static readonly ReviewerName ReviewersName = ReviewerName.From("Rita Reviewer");
    public static readonly ReviewerName ApproversName = ReviewerName.From("Anton Approver");

    public static CourseVersion Draft(string title = "Hygiene 2027") =>
        CourseVersion.DraftFirst(
            CourseVersionIdentifier.New(),
            CourseIdentifier.New(),
            CourseTitle.From(title),
            Author);

    public static CourseVersion DraftWithChapter(
        out ChapterIdentifier chapter,
        string title = "Hygiene 2027")
    {
        var version = Draft(title);
        chapter = ChapterIdentifier.New();
        (version.AddChapter(TextChapter(
            chapter,
            "Händehygiene",
            "Hände vor und nach …")) is ChapterIdentifier).ShouldBeTrue();
        return version;
    }

    /// <summary>The description every version the builder submits holds (#503: required to submit and publish).</summary>
    public static readonly CourseDescription DefaultDescription = CourseDescription.From("Was die Apotheke täglich für saubere Hände tut.");

    /// <summary>
    /// A draft with one chapter and one approved question, as many as its blueprint asks: ready to be submitted once it is
    /// given a description (#503), which <see cref="InReview(out ChapterIdentifier, string)"/> gives it.
    /// </summary>
    public static CourseVersion ReadyToSubmit(
        out ChapterIdentifier chapter,
        string title = "Hygiene 2027")
    {
        var version = DraftWithChapter(out chapter, title);
        (version.SetBlueprint(
            new TestBlueprint(QuestionCount.From(1), ScorePercent.From(80), RecurrenceInterval.Yearly),
            Author) is Unit).ShouldBeTrue();
        var question = version.AddQuestion(
            QuestionIdentifier.New(),
            SingleChoice(chapter),
            AnswerOptionIdentifier.New).ShouldSucceed();
        (version.ApproveQuestion(question, Author, AuthorsName, Now) is Unit).ShouldBeTrue();
        return version;
    }

    public static CourseVersion ReadyToSubmit(string title = "Hygiene 2027") => ReadyToSubmit(out _, title);

    /// <summary>A draft with a description, one chapter and one approved question, as many as its blueprint asks, submitted by the author.</summary>
    public static CourseVersion InReview(
        out ChapterIdentifier chapter,
        string title = "Hygiene 2027")
    {
        var version = ReadyToSubmit(out chapter, title);
        (version.Describe(DefaultDescription) is Unit).ShouldBeTrue();
        (version.SubmitForReview(Author) is Unit).ShouldBeTrue();
        return version;
    }

    public static CourseVersion InReview(string title = "Hygiene 2027") => InReview(out _, title);

    /// <summary>
    /// A version of two questions, submitted by the author: the author approved the first before submitting, the
    /// given editor the second, under <see cref="ApproversName"/>, before the submission or while the version is in review.
    /// </summary>
    public static CourseVersion InReviewWithASecondApprover(
        PersonIdentifier approver,
        bool approvedWhileInReview = true)
    {
        var version = DraftWithChapter(out var chapter);
        (version.Describe(DefaultDescription) is Unit).ShouldBeTrue();
        (version.SetBlueprint(
            new TestBlueprint(QuestionCount.From(2), ScorePercent.From(80), RecurrenceInterval.Yearly),
            Author) is Unit).ShouldBeTrue();
        var first = version.AddQuestion(
            QuestionIdentifier.New(),
            SingleChoice(chapter),
            AnswerOptionIdentifier.New).ShouldSucceed();
        var second = version.AddQuestion(
            QuestionIdentifier.New(),
            SingleChoice(chapter),
            AnswerOptionIdentifier.New).ShouldSucceed();
        (version.ApproveQuestion(first, Author, AuthorsName, Now) is Unit).ShouldBeTrue();
        if (!approvedWhileInReview)
        {
            (version.ApproveQuestion(second, approver, ApproversName, Now) is Unit).ShouldBeTrue();
        }

        (version.SubmitForReview(Author) is Unit).ShouldBeTrue();
        if (approvedWhileInReview)
        {
            (version.ApproveQuestion(second, approver, ApproversName, Now) is Unit).ShouldBeTrue();
        }

        return version;
    }

    public static CourseVersion Published(
        out ChapterIdentifier chapter,
        string title = "Hygiene 2027")
    {
        var version = InReview(out chapter, title);
        (version.Publish(Reviewer, ReviewPolicy.FourEyes, Now) is Unit).ShouldBeTrue();
        return version;
    }

    public static CourseVersion Published(string title = "Hygiene 2027") => Published(out _, title);

    /// <summary>A version published with exactly the given chapters, its one approved question on the first.</summary>
    public static CourseVersion PublishedWith(
        string title,
        params Chapter[] chapters)
    {
        var version = CourseVersion.DraftFirst(
            CourseVersionIdentifier.New(),
            CourseIdentifier.New(),
            CourseTitle.From(title),
            Author);
        foreach (var chapter in chapters)
        {
            (version.AddChapter(chapter) is ChapterIdentifier).ShouldBeTrue();
        }

        (version.SetBlueprint(
            new TestBlueprint(QuestionCount.From(1), ScorePercent.From(80), RecurrenceInterval.Yearly),
            Author) is Unit).ShouldBeTrue();
        var question = version.AddQuestion(
            QuestionIdentifier.New(),
            SingleChoice(chapters[0].Id),
            AnswerOptionIdentifier.New).ShouldSucceed();
        (version.ApproveQuestion(question, Author, AuthorsName, Now) is Unit).ShouldBeTrue();
        (version.Describe(DefaultDescription) is Unit).ShouldBeTrue();
        (version.SubmitForReview(Author) is Unit).ShouldBeTrue();
        (version.Publish(Reviewer, ReviewPolicy.FourEyes, Now) is Unit).ShouldBeTrue();
        return version;
    }

    /// <summary>The next version of a published one, its copied question still approved, submitted by the author.</summary>
    public static CourseVersion NextInReview(CourseVersion published)
    {
        var next = published.DraftNext(
            CourseVersionIdentifier.New(),
            Author,
            ChapterIdentifier.New,
            QuestionIdentifier.New,
            AnswerOptionIdentifier.New).ShouldSucceed();
        (next.SubmitForReview(Author) is Unit).ShouldBeTrue();
        return next;
    }

    public static Chapter TextChapter(
        ChapterIdentifier id,
        string title = "Händehygiene",
        string text = "Hände vor und nach …") =>
        Chapter.OfText(id, ChapterTitle.From(title), MarkdownText.From(text));

    public static DraftedQuestion SingleChoice(ChapterIdentifier chapter) =>
        new(
            QuestionText.From("Wann desinfizieren Sie die Hände?"),
            QuestionType.SingleChoice,
            chapter,
            [(AnswerText.From("Vor jedem Kundenkontakt mit Rezeptur"), Correctness.Correct), (AnswerText.From("Einmal am Tag"), Correctness.Incorrect)]);
}

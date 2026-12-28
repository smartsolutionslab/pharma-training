using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions.Events;
using static SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions.CourseVersionBuilder;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;

/// <summary>The rules of the CourseVersion aggregate the reference tests do not reach.</summary>
public class CourseVersionCoverageTests
{
    [Fact]
    public void A_first_draft_holds_its_course_title_and_editor_and_nothing_else_yet()
    {
        var id = CourseVersionIdentifier.New();
        var course = CourseIdentifier.New();

        var version = CourseVersion.DraftFirst(id, course, CourseTitle.From("Hygiene 2027"), Author);

        version.Id.ShouldBe(id);
        version.Course.ShouldBe(course);
        version.Title.ShouldBe(CourseTitle.From("Hygiene 2027"));
        version.CreatedBy.ShouldBe(Author);
        version.Chapters.ShouldBeEmpty();
        version.Questions.ShouldBeEmpty();
        version.SubmittedBy.ShouldBeNull();
        version.PublishedBy.ShouldBeNull();
        version.PublishedAt.ShouldBeNull();
        version.DomainEvents.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("add a chapter")]
    [InlineData("replace a chapter")]
    [InlineData("remove a chapter")]
    [InlineData("reorder the chapters")]
    [InlineData("set the blueprint")]
    [InlineData("apply an ai test draft")]
    [InlineData("add a question")]
    [InlineData("edit a question")]
    [InlineData("remove a question")]
    public void Only_a_draft_changes_its_content(string edit)
    {
        var inReview = InReview(out var reviewedChapter);
        var published = Published(out var publishedChapter);

        var refusedInReview = Refusal(inReview, reviewedChapter, edit);
        var refusedPublished = Refusal(published, publishedChapter, edit);

        refusedInReview.ShouldBe(new NotADraft(inReview.Id, CourseVersionStatus.InReview));
        refusedInReview.Code.ShouldBe("editorial.not-a-draft");
        refusedPublished.ShouldBe(new NotADraft(published.Id, CourseVersionStatus.Published));
        inReview.Chapters.ShouldHaveSingleItem().Id.ShouldBe(reviewedChapter);
        inReview.Questions.ShouldHaveSingleItem();
        inReview.Title.ShouldBe(CourseTitle.From("Hygiene 2027"));
        published.Chapters.ShouldHaveSingleItem().Id.ShouldBe(publishedChapter);
        published.Questions.ShouldHaveSingleItem();
    }

    [Fact]
    public void A_question_of_a_published_version_is_no_longer_approved()
    {
        var published = Published();

        published.ApproveQuestion(published.Questions.Single().Id, Author, AuthorsName, Now).ShouldBeRefused()
            .ShouldBe(new NotADraft(published.Id, CourseVersionStatus.Published));
    }

    [Fact]
    public void A_chapter_is_added_at_the_end_and_its_id_answered()
    {
        var version = DraftWithChapter(out var first);
        var second = ChapterIdentifier.New();

        var added = version.AddChapter(TextChapter(second, "Flächendesinfektion", "Wischen, nicht sprühen."));

        added.ShouldSucceed().ShouldBe(second);
        version.Chapters.Select(chapter => chapter.Id).ShouldBe([first, second]);
        var chapter = version.Chapters[1];
        chapter.Title.ShouldBe(ChapterTitle.From("Flächendesinfektion"));
        chapter.Kind.ShouldBe(ChapterKind.Text);
        chapter.Text.ShouldBe(MarkdownText.From("Wischen, nicht sprühen."));
        chapter.File.ShouldBeNull();
        chapter.Duration.ShouldBeNull();
    }

    [Fact]
    public void A_pdf_chapter_holds_its_file_and_a_video_chapter_its_file_and_length()
    {
        var pdf = Chapter.OfPdf(
            ChapterIdentifier.New(),
            ChapterTitle.From("Hygieneplan"),
            BlobReference.From("courses/plan.pdf"),
            PdfTextExtraction.NoText,
            null);
        var video = Chapter.OfVideo(
            ChapterIdentifier.New(),
            ChapterTitle.From("Vorführung"),
            BlobReference.From("courses/demo.mp4"),
            VideoDuration.From(90));

        pdf.Kind.ShouldBe(ChapterKind.Pdf);
        pdf.File.ShouldBe(BlobReference.From("courses/plan.pdf"));
        pdf.Text.ShouldBeNull();
        pdf.Duration.ShouldBeNull();
        video.Kind.ShouldBe(ChapterKind.Video);
        video.File.ShouldBe(BlobReference.From("courses/demo.mp4"));
        video.Duration.ShouldBe(VideoDuration.From(90));
        video.Text.ShouldBeNull();
    }

    [Fact]
    public void Replacing_a_chapter_changes_its_content_in_its_place()
    {
        var version = DraftWithChapter(out var first);
        var second = ChapterIdentifier.New();
        (version.AddChapter(TextChapter(
            second,
            "Flächendesinfektion",
            "Wischen.")) is ChapterIdentifier).ShouldBeTrue();
        var stored = version.Chapters[0];

        var replaced = version.ReplaceChapter(
            Chapter.OfPdf(
                first,
                ChapterTitle.From("Hygieneplan"),
                BlobReference.From("courses/plan.pdf"),
                PdfTextExtraction.NoText,
                null),
            Author);

        (replaced is Unit).ShouldBeTrue();
        version.Chapters.Select(chapter => chapter.Id).ShouldBe([first, second]);
        var chapter = version.Chapters[0];
        chapter.ShouldBeSameAs(stored);
        chapter.Title.ShouldBe(ChapterTitle.From("Hygieneplan"));
        chapter.Kind.ShouldBe(ChapterKind.Pdf);
        chapter.File.ShouldBe(BlobReference.From("courses/plan.pdf"));
        chapter.Text.ShouldBeNull();
        chapter.Duration.ShouldBeNull();
    }

    [Fact]
    public void Replacing_a_chapter_with_a_video_takes_its_length_too()
    {
        var version = DraftWithChapter(out var chapter);

        (version.ReplaceChapter(
            Chapter.OfVideo(
                chapter,
                ChapterTitle.From("Vorführung"),
                BlobReference.From("courses/demo.mp4"),
                VideoDuration.From(90)),
            Author) is Unit).ShouldBeTrue();

        var replaced = version.Chapters.ShouldHaveSingleItem();
        replaced.Kind.ShouldBe(ChapterKind.Video);
        replaced.Duration.ShouldBe(VideoDuration.From(90));
        replaced.Text.ShouldBeNull();
    }

    [Fact]
    public void A_chapter_the_version_does_not_hold_is_neither_replaced_nor_removed()
    {
        var version = DraftWithChapter(out var chapter);
        var stranger = ChapterIdentifier.New();

        var replaced = version.ReplaceChapter(TextChapter(stranger), Author);
        var removed = version.RemoveChapter(stranger);

        replaced.ShouldBeRefused().ShouldBe(new ChapterNotFound(version.Id, stranger));
        replaced.ShouldBeRefused().Code.ShouldBe("editorial.chapter-not-found");
        removed.ShouldBeRefused().ShouldBe(new ChapterNotFound(version.Id, stranger));
        version.Chapters.ShouldHaveSingleItem().Id.ShouldBe(chapter);
    }

    [Fact]
    public void Removing_a_chapter_keeps_the_others_and_their_questions()
    {
        var version = DraftWithChapter(out var first);
        var second = ChapterIdentifier.New();
        (version.AddChapter(TextChapter(
            second,
            "Flächendesinfektion",
            "Wischen.")) is ChapterIdentifier).ShouldBeTrue();
        var kept = version.AddQuestion(
            QuestionIdentifier.New(),
            SingleChoice(second),
            AnswerOptionIdentifier.New).ShouldSucceed();

        (version.RemoveChapter(first) is Unit).ShouldBeTrue();

        version.Chapters.ShouldHaveSingleItem().Id.ShouldBe(second);
        version.Questions.ShouldHaveSingleItem().Id.ShouldBe(kept);
    }

    [Fact]
    public void Chapters_are_reordered_to_the_order_given()
    {
        var (version, first, second, third) = ThreeChapters();

        var reordered = version.ReorderChapters([third, first, second]);

        (reordered is Unit).ShouldBeTrue();
        version.Chapters.Select(chapter => chapter.Id).ShouldBe([third, first, second]);
    }

    [Fact]
    public void An_order_that_misses_a_chapter_repeats_one_or_names_a_stranger_is_refused()
    {
        var (version, first, second, third) = ThreeChapters();

        var missing = version.ReorderChapters([third, first]);
        var repeated = version.ReorderChapters([third, first, first]);
        var stranger = version.ReorderChapters([third, first, ChapterIdentifier.New()]);
        var longer = version.ReorderChapters([third, first, second, second]);

        missing.ShouldBeRefused().ShouldBe(new OrderDoesNotMatchChapters(version.Id));
        missing.ShouldBeRefused().Code.ShouldBe("editorial.order-does-not-match");
        repeated.ShouldBeRefused().ShouldBe(new OrderDoesNotMatchChapters(version.Id));
        stranger.ShouldBeRefused().ShouldBe(new OrderDoesNotMatchChapters(version.Id));
        longer.ShouldBeRefused().ShouldBe(new OrderDoesNotMatchChapters(version.Id));
        version.Chapters.Select(chapter => chapter.Id).ShouldBe([first, second, third]);
    }

    [Fact]
    public void A_draft_is_given_a_blueprint()
    {
        var version = Draft();
        var blueprint = new TestBlueprint(QuestionCount.From(5), ScorePercent.From(70), RecurrenceInterval.From(24));

        (version.SetBlueprint(blueprint, Author) is Unit).ShouldBeTrue();

        version.Blueprint.ShouldBe(blueprint);
    }

    [Fact]
    public void A_question_an_editor_adds_is_human_unreviewed_and_holds_its_options()
    {
        var version = DraftWithChapter(out var chapter);
        var id = QuestionIdentifier.New();

        var added = version.AddQuestion(id, SingleChoice(chapter), AnswerOptionIdentifier.New);

        added.ShouldSucceed().ShouldBe(id);
        var question = version.Questions.ShouldHaveSingleItem();
        question.Id.ShouldBe(id);
        question.Text.ShouldBe(QuestionText.From("Wann desinfizieren Sie die Hände?"));
        question.Type.ShouldBe(QuestionType.SingleChoice);
        question.Chapter.ShouldBe(chapter);
        question.Provenance.ShouldBe(Provenance.Human);
        question.Review.ShouldBe(ReviewState.Unreviewed);
        question.ReviewedAt.ShouldBeNull();
        question.Options.Select(option => (option.Text, option.Correctness)).ShouldBe(
            [(AnswerText.From("Vor jedem Kundenkontakt mit Rezeptur"), Correctness.Correct), (AnswerText.From("Einmal am Tag"), Correctness.Incorrect)]);
        question.Options.Select(option => option.Id).Distinct().Count().ShouldBe(2);
    }

    [Fact]
    public void A_question_about_a_chapter_the_version_does_not_hold_is_refused()
    {
        var version = DraftWithChapter(out _);
        var stranger = ChapterIdentifier.New();

        var added = version.AddQuestion(QuestionIdentifier.New(), SingleChoice(stranger), AnswerOptionIdentifier.New);

        added.ShouldBeRefused().ShouldBe(new ChapterNotFound(version.Id, stranger));
        version.Questions.ShouldBeEmpty();
    }

    [Fact]
    public void Editing_a_question_changes_its_text_type_and_options()
    {
        var version = DraftWithChapter(out var chapter);
        var id = version.AddQuestion(
            QuestionIdentifier.New(),
            SingleChoice(chapter),
            AnswerOptionIdentifier.New).ShouldSucceed();
        var multiple = new DraftedQuestion(
            QuestionText.From("Was gehört zur Händehygiene?"),
            QuestionType.MultipleChoice,
            chapter,
            [(AnswerText.From("Waschen"), Correctness.Correct), (AnswerText.From("Desinfizieren"), Correctness.Correct), (AnswerText.From("Nichts"), Correctness.Incorrect)]);

        (version.EditQuestion(id, multiple, Author, AnswerOptionIdentifier.New) is Unit).ShouldBeTrue();

        var question = version.Questions.ShouldHaveSingleItem();
        question.Text.ShouldBe(QuestionText.From("Was gehört zur Händehygiene?"));
        question.Type.ShouldBe(QuestionType.MultipleChoice);
        question.Options.Count.ShouldBe(3);
        question.Provenance.ShouldBe(Provenance.Human);
    }

    [Fact]
    public void A_question_the_version_does_not_hold_is_neither_edited_removed_nor_approved()
    {
        var version = DraftWithChapter(out var chapter);
        var stranger = QuestionIdentifier.New();

        var edited = version.EditQuestion(stranger, SingleChoice(chapter), Author, AnswerOptionIdentifier.New);
        var removed = version.RemoveQuestion(stranger);
        var approved = version.ApproveQuestion(stranger, Author, AuthorsName, Now);

        edited.ShouldBeRefused().ShouldBe(new QuestionNotFound(version.Id, stranger));
        edited.ShouldBeRefused().Code.ShouldBe("editorial.question-not-found");
        removed.ShouldBeRefused().ShouldBe(new QuestionNotFound(version.Id, stranger));
        approved.ShouldBeRefused().ShouldBe(new QuestionNotFound(version.Id, stranger));
    }

    [Fact]
    public void A_removed_question_is_gone()
    {
        var version = DraftWithChapter(out var chapter);
        var id = version.AddQuestion(
            QuestionIdentifier.New(),
            SingleChoice(chapter),
            AnswerOptionIdentifier.New).ShouldSucceed();

        (version.RemoveQuestion(id) is Unit).ShouldBeTrue();

        version.Questions.ShouldBeEmpty();
    }

    [Fact]
    public void An_approval_records_who_approved_and_when()
    {
        var version = DraftWithChapter(out var chapter);
        var id = version.AddQuestion(
            QuestionIdentifier.New(),
            SingleChoice(chapter),
            AnswerOptionIdentifier.New).ShouldSucceed();

        (version.ApproveQuestion(id, Reviewer, ReviewersName, Now) is Unit).ShouldBeTrue();

        var question = version.Questions.ShouldHaveSingleItem();
        question.Review.ShouldBe(ReviewState.Approved);
        question.ReviewedBy.ShouldBe(Reviewer);
        question.ReviewedAt.ShouldBe(Now);
    }

    [Fact]
    public void A_question_with_fewer_than_two_options_cannot_be_approved()
    {
        var version = DraftWithChapter(out var chapter);
        var lonely = new DraftedQuestion(
            QuestionText.From("Wie oft?"),
            QuestionType.SingleChoice,
            chapter,
            [(AnswerText.From("Täglich"), Correctness.Correct)]);
        var id = version.AddQuestion(QuestionIdentifier.New(), lonely, AnswerOptionIdentifier.New).ShouldSucceed();

        var approved = version.ApproveQuestion(id, Author, AuthorsName, Now);

        approved.ShouldBeRefused().ShouldBe(new TooFewAnswers(id));
        approved.ShouldBeRefused().Code.ShouldBe("editorial.too-few-options");
        version.Questions.Single().Review.ShouldBe(ReviewState.Unreviewed);
    }

    [Fact]
    public void A_multiple_choice_question_needs_a_right_answer_to_be_approved()
    {
        var version = DraftWithChapter(out var chapter);
        var wrong = new DraftedQuestion(
            QuestionText.From("Was gehört zur Händehygiene?"),
            QuestionType.MultipleChoice,
            chapter,
            [(AnswerText.From("Nichts"), Correctness.Incorrect), (AnswerText.From("Gar nichts"), Correctness.Incorrect)]);
        var right = new DraftedQuestion(
            QuestionText.From("Was gehört zur Händehygiene?"),
            QuestionType.MultipleChoice,
            chapter,
            [(AnswerText.From("Waschen"), Correctness.Correct), (AnswerText.From("Nichts"), Correctness.Incorrect)]);
        var refused = version.AddQuestion(QuestionIdentifier.New(), wrong, AnswerOptionIdentifier.New).ShouldSucceed();
        var accepted = version.AddQuestion(QuestionIdentifier.New(), right, AnswerOptionIdentifier.New).ShouldSucceed();

        var refusal = version.ApproveQuestion(refused, Author, AuthorsName, Now);
        var approval = version.ApproveQuestion(accepted, Author, AuthorsName, Now);

        refusal.ShouldBeRefused().ShouldBe(new MultipleChoiceNeedsACorrect(refused));
        refusal.ShouldBeRefused().Code.ShouldBe("editorial.multiple-choice-a-correct");
        (approval is Unit).ShouldBeTrue();
    }

    [Fact]
    public void A_question_in_review_can_still_be_approved()
    {
        var version = DraftWithChapter(out var chapter);
        (version.SetBlueprint(
            new TestBlueprint(QuestionCount.From(1), ScorePercent.From(80), RecurrenceInterval.Yearly),
            Author) is Unit).ShouldBeTrue();
        var id = version.AddQuestion(
            QuestionIdentifier.New(),
            SingleChoice(chapter),
            AnswerOptionIdentifier.New).ShouldSucceed();
        (version.Describe(CourseVersionBuilder.DefaultDescription) is Unit).ShouldBeTrue();
        (version.SubmitForReview(Author) is Unit).ShouldBeTrue();

        (version.ApproveQuestion(id, Reviewer, ReviewersName, Now) is Unit).ShouldBeTrue();

        version.Questions.Single().Review.ShouldBe(ReviewState.Approved);
    }

    [Fact]
    public void An_ai_draft_about_a_chapter_the_version_does_not_hold_is_refused_whole()
    {
        var version = DraftWithChapter(out var chapter);
        var stranger = ChapterIdentifier.New();

        var applied = version.ApplyAiTestDraft(
            [SingleChoice(chapter), SingleChoice(stranger)],
            QuestionIdentifier.New,
            AnswerOptionIdentifier.New);

        applied.ShouldBeRefused().ShouldBe(new ChapterNotFound(version.Id, stranger));
        version.Questions.ShouldBeEmpty();
        version.DomainEvents.OfType<AiTestDraftApplied>().ShouldBeEmpty();
    }

    [Fact]
    public void An_applied_ai_draft_is_recorded_with_how_many_questions_it_drafted()
    {
        var version = DraftWithChapter(out var chapter);

        version.ApplyAiTestDraft(
            [SingleChoice(chapter), SingleChoice(chapter)],
            QuestionIdentifier.New,
            AnswerOptionIdentifier.New).ShouldSucceed();

        version.DomainEvents.OfType<AiTestDraftApplied>().ShouldHaveSingleItem().ShouldBe(new AiTestDraftApplied(
            version.Id,
            QuestionCount.From(2)));
    }

    [Fact]
    public void A_version_without_chapters_cannot_be_submitted()
    {
        var version = Draft();

        var submitted = version.SubmitForReview(Author);

        submitted.ShouldBeRefused().Value.ShouldBe(new NoChapters(version.Id));
        submitted.ShouldBeRefused().Value.ShouldBeOfType<NoChapters>().Code.ShouldBe("editorial.no-chapters");
        version.Status.ShouldBe(CourseVersionStatus.Draft);
    }

    [Fact]
    public void A_test_short_of_its_blueprint_is_refused_as_incomplete()
    {
        var version = DraftWithChapter(out _);

        var submitted = version.SubmitForReview(Author);

        var incomplete = submitted.ShouldBeRefused().Value.ShouldBeOfType<TestIncomplete>();
        incomplete.ShouldBe(new TestIncomplete(version.Id, QuestionCount.Default, QuestionCount.From(0)));
        incomplete.Code.ShouldBe("editorial.test-incomplete");
        incomplete.Message.ShouldBe("The test does not have the number of questions its blueprint asks for.");
    }

    [Fact]
    public void Submitting_puts_the_version_in_review_and_records_who_submitted_it()
    {
        var version = InReview();

        version.Status.ShouldBe(CourseVersionStatus.InReview);
        version.SubmittedBy.ShouldBe(Author);
        version.DomainEvents.OfType<SubmittedForReview>().ShouldHaveSingleItem().ShouldBe(new SubmittedForReview(
            version.Id,
            Author));
    }

    [Fact]
    public void A_version_in_review_is_not_submitted_again()
    {
        var version = InReview();

        version.SubmitForReview(Author).ShouldBeRefused().Value.ShouldBe(new NotADraft(
            version.Id,
            CourseVersionStatus.InReview));
    }

    [Fact]
    public void A_version_in_review_returns_to_draft_and_a_draft_does_not()
    {
        var draft = Draft();
        var inReview = InReview();

        var fromDraft = draft.ReturnToDraft(
            Reviewer,
            ReviewersName,
            ReturnReason.From("Kapitel 2 braucht eine Quelle."),
            Now);
        var fromReview = inReview.ReturnToDraft(
            Reviewer,
            ReviewersName,
            ReturnReason.From("Kapitel 2 braucht eine Quelle."),
            Now);

        fromDraft.ShouldBeRefused().Value.ShouldBe(new NotInReview(draft.Id, CourseVersionStatus.Draft));
        fromDraft.ShouldBeRefused().Value.ShouldBeOfType<NotInReview>().Code.ShouldBe("editorial.not-in-review");
        (fromReview is CourseVersionReturn).ShouldBeTrue();
        inReview.Status.ShouldBe(CourseVersionStatus.Draft);
    }

    [Fact]
    public void A_draft_is_not_published()
    {
        var version = DraftWithChapter(out _);

        version.Publish(
            Reviewer,
            ReviewPolicy.SingleEditor,
            Now).ShouldBeRefused().Value.ShouldBe(new NotInReview(version.Id, CourseVersionStatus.Draft));
        version.Status.ShouldBe(CourseVersionStatus.Draft);
    }

    [Fact]
    public void Publishing_records_who_published_and_when_and_announces_the_version()
    {
        var version = InReview();

        (version.Publish(Reviewer, ReviewPolicy.FourEyes, Now) is Unit).ShouldBeTrue();

        version.Status.ShouldBe(CourseVersionStatus.Published);
        version.PublishedBy.ShouldBe(Reviewer);
        version.PublishedAt.ShouldBe(Now);
        version.DomainEvents.OfType<CourseVersionPublished>().ShouldHaveSingleItem()
            .ShouldBe(new CourseVersionPublished(version.Id, version.Course, VersionNumber.First, Now));
    }

    [Fact]
    public void The_codes_of_the_publishing_refusals_are_stable()
    {
        var unapproved = Draft();
        var chapter = ChapterIdentifier.New();
        (unapproved.AddChapter(TextChapter(chapter)) is ChapterIdentifier).ShouldBeTrue();
        (unapproved.SetBlueprint(
            new TestBlueprint(QuestionCount.From(1), ScorePercent.From(80), RecurrenceInterval.Yearly),
            Author) is Unit).ShouldBeTrue();
        unapproved.AddQuestion(
            QuestionIdentifier.New(),
            SingleChoice(chapter),
            AnswerOptionIdentifier.New).ShouldSucceed();
        (unapproved.Describe(CourseVersionBuilder.DefaultDescription) is Unit).ShouldBeTrue();
        (unapproved.SubmitForReview(Author) is Unit).ShouldBeTrue();
        var approved = InReview();

        unapproved.Publish(
            Reviewer,
            ReviewPolicy.SingleEditor,
            Now).ShouldBeRefused().Value.ShouldBeOfType<QuestionNotApproved>().Code.ShouldBe("editorial.question-not-approved");
        approved.Publish(
            Author,
            ReviewPolicy.FourEyes,
            Now).ShouldBeRefused().Value.ShouldBeOfType<FourEyesRequired>().Code.ShouldBe("editorial.four-eyes");
    }

    [Fact]
    public void A_draft_is_not_retired()
    {
        var version = Draft();

        var retired = version.Retire(Reviewer, Now);

        retired.ShouldBeRefused().Value.ShouldBe(new NotPublished(version.Id, CourseVersionStatus.Draft));
        retired.ShouldBeRefused().Value.ShouldBeOfType<NotPublished>().Code.ShouldBe("editorial.not-published");
        version.Status.ShouldBe(CourseVersionStatus.Draft);
    }

    [Fact]
    public void A_published_version_is_retired_and_its_retirement_announced()
    {
        var version = Published();

        (version.Retire(Reviewer, Now) is Unit).ShouldBeTrue();

        version.Status.ShouldBe(CourseVersionStatus.Retired);
        var expected = new CourseVersionRetired(
            version.Id,
            version.Course,
            Reviewer);
        version.DomainEvents.OfType<CourseVersionRetired>().ShouldHaveSingleItem().ShouldBe(expected);
    }

    [Fact]
    public void A_superseded_version_is_retired_too()
    {
        var version = Published();
        version.Supersede();

        (version.Retire(Reviewer, Now) is Unit).ShouldBeTrue();

        version.Status.ShouldBe(CourseVersionStatus.Retired);
        version.DomainEvents.OfType<CourseVersionRetired>().ShouldHaveSingleItem();
    }

    [Fact]
    public void Only_a_published_version_is_superseded()
    {
        var draft = Draft();
        var inReview = InReview();
        var published = Published();

        draft.Supersede();
        inReview.Supersede();
        published.Supersede();

        draft.Status.ShouldBe(CourseVersionStatus.Draft);
        inReview.Status.ShouldBe(CourseVersionStatus.InReview);
        published.Status.ShouldBe(CourseVersionStatus.Superseded);
    }

    [Fact]
    public void A_retired_version_is_neither_superseded_nor_retired_again()
    {
        var version = Published();
        (version.Retire(Reviewer, Now) is Unit).ShouldBeTrue();

        version.Supersede();
        var again = version.Retire(Reviewer, Now);

        version.Status.ShouldBe(CourseVersionStatus.Retired);
        again.ShouldBeRefused().Value.ShouldBe(new NotPublished(version.Id, CourseVersionStatus.Retired));
    }

    [Fact]
    public void Only_a_published_version_has_a_next_one()
    {
        var draft = Draft();
        var inReview = InReview();

        var fromDraft = draft.DraftNext(
            CourseVersionIdentifier.New(),
            Author,
            ChapterIdentifier.New,
            QuestionIdentifier.New,
            AnswerOptionIdentifier.New);
        var fromReview = inReview.DraftNext(
            CourseVersionIdentifier.New(),
            Author,
            ChapterIdentifier.New,
            QuestionIdentifier.New,
            AnswerOptionIdentifier.New);

        fromDraft.ShouldBeRefused().ShouldBe(new NotPublished(draft.Id, CourseVersionStatus.Draft));
        fromReview.ShouldBeRefused().ShouldBe(new NotPublished(inReview.Id, CourseVersionStatus.InReview));
    }

    [Fact]
    public void The_next_version_is_a_draft_of_the_same_course_by_the_editor_who_started_it()
    {
        var published = Published(out var chapter);
        var id = CourseVersionIdentifier.New();

        var next = published.DraftNext(
            id,
            Reviewer,
            ChapterIdentifier.New,
            QuestionIdentifier.New,
            AnswerOptionIdentifier.New).ShouldSucceed();

        next.Id.ShouldBe(id);
        next.Course.ShouldBe(published.Course);
        next.Title.ShouldBe(published.Title);
        next.Blueprint.ShouldBe(published.Blueprint);
        next.CreatedBy.ShouldBe(Reviewer);
        next.SubmittedBy.ShouldBeNull();
        next.PublishedBy.ShouldBeNull();
        var copied = next.Chapters.ShouldHaveSingleItem();
        copied.Title.ShouldBe(published.Chapters.Single().Title);
        copied.Text.ShouldBe(published.Chapters.Single().Text);
        copied.Id.ShouldNotBe(chapter);
        var question = next.Questions.ShouldHaveSingleItem();
        question.Id.ShouldNotBe(published.Questions.Single().Id);
        question.ReviewedBy.ShouldBe(Author);
        question.ReviewedAt.ShouldBe(Now);
        question.Options.Select(option => option.Id).ShouldNotContain(published.Questions.Single().Options[0].Id);
        published.Status.ShouldBe(CourseVersionStatus.Published);
    }

    private static DomainError Refusal(
        CourseVersion version,
        ChapterIdentifier chapter,
        string edit) => edit switch
        {
            "add a chapter" => version.AddChapter(TextChapter(ChapterIdentifier.New())).ShouldBeRefused(),
            "replace a chapter" => version.ReplaceChapter(
                TextChapter(chapter, "Neu", "Neu: …"),
                Author).ShouldBeRefused(),
            "remove a chapter" => version.RemoveChapter(chapter).ShouldBeRefused(),
            "reorder the chapters" => version.ReorderChapters([chapter]).ShouldBeRefused(),
            "set the blueprint" => version.SetBlueprint(TestBlueprint.Default, Author).ShouldBeRefused(),
            "apply an ai test draft" => version.ApplyAiTestDraft(
                [SingleChoice(chapter)],
                QuestionIdentifier.New,
                AnswerOptionIdentifier.New).ShouldBeRefused(),
            "add a question" => version.AddQuestion(
                QuestionIdentifier.New(),
                SingleChoice(chapter),
                AnswerOptionIdentifier.New).ShouldBeRefused(),
            "edit a question" => version.EditQuestion(
                version.Questions.Single().Id,
                SingleChoice(chapter),
                Author,
                AnswerOptionIdentifier.New).ShouldBeRefused(),
            "remove a question" => version.RemoveQuestion(version.Questions.Single().Id).ShouldBeRefused(),
            _ => throw new InvalidOperationException($"No edit is called '{edit}'."),
        };

    private static (CourseVersion Version, ChapterIdentifier First, ChapterIdentifier Second, ChapterIdentifier Third) ThreeChapters()
    {
        var version = DraftWithChapter(out var first);
        var second = ChapterIdentifier.New();
        var third = ChapterIdentifier.New();
        (version.AddChapter(TextChapter(
            second,
            "Flächendesinfektion",
            "Wischen.")) is ChapterIdentifier).ShouldBeTrue();
        (version.AddChapter(TextChapter(
            third,
            "Arbeitskleidung",
            "Kittel wechseln.")) is ChapterIdentifier).ShouldBeTrue();
        return (version, first, second, third);
    }
}

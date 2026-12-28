using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Queries.GetCourseVersion;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using static SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions.CourseVersionBuilder;
using static SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions.QuestionDrafts;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;

public class GetCourseVersionQuestionsTests
{
    [Fact]
    public async Task A_version_is_read_with_its_questions_in_order_counted_from_one_with_their_review()
    {
        var store = new InMemoryCourseVersionStore();
        var version = DraftWithApprovedQuestion(out var first, out var approved);
        var second = ChapterIdentifier.New();
        (version.AddChapter(TextChapter(
            second,
            "Flächendesinfektion",
            "Wischen.")) is ChapterIdentifier).ShouldBeTrue();
        var unreviewed = version.AddQuestion(
            QuestionIdentifier.New(),
            MultipleChoice(second),
            AnswerOptionIdentifier.New).ShouldSucceed();
        store.Stored.Add(version);

        var fakeBlobUrls = new FakeBlobUrls(new FakeTimeProvider());
        var handler = new GetCourseVersionHandler(store, fakeBlobUrls, NullLogger<GetCourseVersionHandler>.Instance);
        var read = await handler.HandleAsync(
            new GetCourseVersion(version.Id.Value),
            TestContext.Current.CancellationToken);

        var questions = read.ShouldSucceed().Questions;
        questions.Select(question => (question.Id, question.Position, question.ChapterId)).ShouldBe(
        [
            (approved.Value, 1, first.Value),
            (unreviewed.Value, 2, second.Value),
        ]);
        questions[0].Review.ShouldBe(EditorialQuestionReview.Approved);
        questions[0].ReviewedBy.ShouldBe(Author.Value);
        questions[0].ReviewedAt.ShouldBe(Now.Value);
        questions[1].Review.ShouldBe(EditorialQuestionReview.Unreviewed);
        questions[1].ReviewedBy.ShouldBeNull();
        questions.ShouldAllBe(question => question.Provenance == EditorialQuestionProvenance.Human);
    }

    [Fact]
    public async Task A_version_is_read_with_each_questions_reviewer_name_and_approval_time()
    {
        var store = new InMemoryCourseVersionStore();
        var version = DraftWithApprovedQuestion(out var chapter, out _);
        version.AddQuestion(
            QuestionIdentifier.New(),
            MultipleChoice(chapter),
            AnswerOptionIdentifier.New).ShouldSucceed();
        store.Stored.Add(version);

        var fakeBlobUrls = new FakeBlobUrls(new FakeTimeProvider());
        var handler = new GetCourseVersionHandler(store, fakeBlobUrls, NullLogger<GetCourseVersionHandler>.Instance);
        var read = await handler.HandleAsync(
            new GetCourseVersion(version.Id.Value),
            TestContext.Current.CancellationToken);

        read.ShouldSucceed().Questions.Select(question => (question.ApprovedByName, question.ApprovedAt)).ShouldBe(
        [
            (AuthorsName.Value, Now.Value),
            (null, null),
        ]);
    }
}

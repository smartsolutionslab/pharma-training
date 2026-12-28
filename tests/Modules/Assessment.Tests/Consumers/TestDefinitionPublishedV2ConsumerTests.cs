using Microsoft.Extensions.Time.Testing;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Contracts.Assessment;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.Consumers;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.ReadModels;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Tests.Consumers;

/// <summary>
/// #547: Assessment takes a published test from <see cref="TestDefinitionPublishedV2"/>, its questions from the
/// <see cref="TestDefinitionContentV1"/> document read through <see cref="IClaimCheckReads"/> into its own copy
/// (<c>course-versions/{version}/test-definition-{sha256}.json</c>), stored once as it first arrived (ADR 0019, ADR 0054). A
/// version it already holds reads nothing; one whose claim check expired before Assessment copied it is asked for again
/// with <see cref="AssessmentTestDefinitionRequestedV1"/> and nothing stored; a document of another version, or one a guard
/// refuses, stores nothing.
/// </summary>
public class TestDefinitionPublishedV2ConsumerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset Valid = Now.AddMinutes(15);

    private static readonly DateTimeOffset Expired = Now.AddDays(-3);

    private readonly FakeTimeProvider time = new(Now);

    private readonly InMemoryTestDefinitionCopies copies = new();

    private readonly FakeClaimCheckReads claimChecks;

    public TestDefinitionPublishedV2ConsumerTests() => claimChecks = new FakeClaimCheckReads(time);

    [Fact]
    public async Task A_published_test_definition_is_stored_with_its_questions_options_and_correctness_in_order()
    {
        var courseId = Guid.CreateVersion7();
        var courseVersionId = Guid.CreateVersion7();
        var single = TestDefinitionEvents.SingleChoice("Ist Händewaschen Pflicht?");
        var multiple = TestDefinitionEvents.MultipleChoice("Was gehört zur Schutzkleidung?");

        await Consumer().HandleAsync(
            Publish(courseId, courseVersionId, 80, 3, [single, multiple]),
            TestContext.Current.CancellationToken);

        var copy = copies.Definitions.ShouldHaveSingleItem();
        copy.CourseVersionId.Value.ShouldBe(courseVersionId);
        copy.CourseId.Value.ShouldBe(courseId);
        copy.PassingScorePercent.Value.ShouldBe(80);
        copy.MaxAttempts.Value.ShouldBe(3);
        copy.Questions
            .OrderBy(question => question.Position.Value)
            .Select(question => (question.CourseVersionId.Value, question.QuestionId.Value, question.Position.Value, question.ChapterId.Value, question.Type, question.Text.Value))
            .ShouldBe(
            [
                (courseVersionId, single.QuestionId, 1, single.ChapterId, TestQuestionType.SingleChoice, single.Text),
                (courseVersionId, multiple.QuestionId, 2, multiple.ChapterId, TestQuestionType.MultipleChoice, multiple.Text),
            ]);
        copy.Questions
            .OrderBy(question => question.Position.Value)
            .SelectMany(question => question.Options.OrderBy(option => option.Position.Value))
            .Select(option => (option.CourseVersionId.Value, option.QuestionId.Value, option.OptionId.Value, option.Position.Value, option.Text.Value, option.IsCorrect.Value))
            .ShouldBe(
            [
                (courseVersionId, single.QuestionId, single.Options[0].AnswerOptionId, 1, "Ja", true),
                (courseVersionId, single.QuestionId, single.Options[1].AnswerOptionId, 2, "Nein", false),
                (courseVersionId, multiple.QuestionId, multiple.Options[0].AnswerOptionId, 1, "Handschuhe", true),
                (courseVersionId, multiple.QuestionId, multiple.Options[1].AnswerOptionId, 2, "Kittel", true),
                (courseVersionId, multiple.QuestionId, multiple.Options[2].AnswerOptionId, 3, "Schmuck", false),
            ]);
        copies.Commits.ShouldBe(1);
        copies.Published.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_document_is_read_from_the_released_url_into_a_copy_named_after_the_version_and_its_hash()
    {
        var courseVersionId = Guid.CreateVersion7();
        var published = Publish(
            Guid.CreateVersion7(),
            courseVersionId,
            80,
            3,
            [TestDefinitionEvents.SingleChoice("Erste Frage")]);

        await Consumer().HandleAsync(published, TestContext.Current.CancellationToken);

        var (source, sha256, copy) = claimChecks.Reads.ShouldHaveSingleItem();
        source.ShouldBe(new BlobUrl(published.Questions.ReadUrl, published.Questions.ExpiresAt));
        sha256.ShouldBe(published.Questions.Sha256);
        copy.ShouldBe(BlobName.From($"course-versions/{courseVersionId:D}/test-definition-{published.Questions.Sha256}.json"));
    }

    [Fact]
    public async Task A_definition_whose_copy_assessment_already_holds_is_stored_from_that_copy_although_its_url_has_expired()
    {
        var courseVersionId = Guid.CreateVersion7();
        var question = TestDefinitionEvents.SingleChoice("Erste Frage");
        var document = ContentDocuments.Serialize(new TestDefinitionContentV1(courseVersionId, [question]));
        var questions = TestDefinitionEvents.Release(document, Expired);
        claimChecks.Copies[BlobName.From($"course-versions/{courseVersionId:D}/test-definition-{questions.Sha256}.json")] = document;

        await Consumer().HandleAsync(
            TestDefinitionEvents.PublishedV2(Guid.CreateVersion7(), courseVersionId, 80, 3, questions),
            TestContext.Current.CancellationToken);

        copies.Definitions.ShouldHaveSingleItem().Questions.ShouldHaveSingleItem().QuestionId.Value.ShouldBe(question.QuestionId);
        copies.Published.ShouldBeEmpty();
        claimChecks.CopiesMade.ShouldBe(0);
    }

    [Fact]
    public async Task A_definition_released_again_with_a_new_url_is_read_through_the_same_copy()
    {
        var courseVersionId = Guid.CreateVersion7();
        List<TestQuestionV1> questions = [TestDefinitionEvents.SingleChoice("Erste Frage")];
        var first = Publish(Guid.CreateVersion7(), courseVersionId, 80, 3, questions);
        var again = Publish(first.CourseId, courseVersionId, 80, 3, questions);

        // The first attempt copies the document, then fails to commit; the redelivery is a release with a fresh URL.
        await new TestDefinitionPublishedV2Consumer(
            new InMemoryTestDefinitionCopies(),
            new FailingAssessmentUnitOfWork(),
            claimChecks).HandleAsync(first, TestContext.Current.CancellationToken)
            .ShouldThrowAsync<InvalidOperationException>();
        await Consumer().HandleAsync(again, TestContext.Current.CancellationToken);

        again.Questions.ReadUrl.ShouldNotBe(first.Questions.ReadUrl);
        claimChecks.Reads.Select(read => read.Copy).Distinct().ShouldHaveSingleItem();
        claimChecks.CopiesMade.ShouldBe(1);
        copies.Definitions.ShouldHaveSingleItem().CourseVersionId.Value.ShouldBe(courseVersionId);
    }

    [Fact]
    public async Task A_definition_whose_url_expired_before_assessment_copied_it_is_requested_again_and_nothing_stored()
    {
        var courseVersionId = Guid.CreateVersion7();
        var document = ContentDocuments.Serialize(new TestDefinitionContentV1(
            courseVersionId,
            [TestDefinitionEvents.SingleChoice("Erste Frage")]));
        var published = TestDefinitionEvents.PublishedV2(
            Guid.CreateVersion7(),
            courseVersionId,
            80,
            3,
            TestDefinitionEvents.Release(document, Expired));

        await Consumer().HandleAsync(published, TestContext.Current.CancellationToken);

        copies.Definitions.ShouldBeEmpty();
        copies.Published.ShouldHaveSingleItem().ShouldBeOfType<AssessmentTestDefinitionRequestedV1>().CourseVersionId.ShouldBe(courseVersionId);
        copies.Commits.ShouldBe(1);
    }

    [Fact]
    public async Task A_definition_delivered_twice_is_stored_once_as_it_first_arrived_and_its_content_is_not_read_again()
    {
        var consumer = Consumer();
        var firstQuestion = TestDefinitionEvents.SingleChoice("Erste Frage");
        var first = Publish(Guid.CreateVersion7(), Guid.CreateVersion7(), 80, 3, [firstQuestion]);
        await consumer.HandleAsync(first, TestContext.Current.CancellationToken);
        claimChecks.Reads.Clear();

        // The same version again, republished under a new event identifier and with other content, then released with an
        // expired URL: the first copy wins, and neither is read nor asked for again.
        await consumer.HandleAsync(
            Publish(
                first.CourseId,
                first.CourseVersionId,
                50,
                5,
                [TestDefinitionEvents.MultipleChoice("Andere Frage"), TestDefinitionEvents.SingleChoice("Noch eine")]),
            TestContext.Current.CancellationToken);
        await consumer.HandleAsync(
            TestDefinitionEvents.PublishedV2(
                first.CourseId,
                first.CourseVersionId,
                80,
                3,
                TestDefinitionEvents.Release([], Expired)),
            TestContext.Current.CancellationToken);

        var copy = copies.Definitions.ShouldHaveSingleItem();
        copy.PassingScorePercent.Value.ShouldBe(80);
        copy.MaxAttempts.Value.ShouldBe(3);
        copy.Questions.ShouldHaveSingleItem().QuestionId.Value.ShouldBe(firstQuestion.QuestionId);
        copies.Commits.ShouldBe(1);
        copies.Published.ShouldBeEmpty();
        claimChecks.Reads.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_document_of_another_version_is_refused_and_nothing_stored()
    {
        var document = ContentDocuments.Serialize(new TestDefinitionContentV1(
            Guid.CreateVersion7(),
            [TestDefinitionEvents.SingleChoice("Erste Frage")]));
        var questions = TestDefinitionEvents.Release(document, Valid);
        claimChecks.Serve(questions.ReadUrl, document);

        var refused = await Should.ThrowAsync<GuardException>(() =>
            Consumer().HandleAsync(
                TestDefinitionEvents.PublishedV2(Guid.CreateVersion7(), Guid.CreateVersion7(), 80, 3, questions),
                TestContext.Current.CancellationToken));

        refused.ParamName.ShouldBe(nameof(TestDefinitionContentV1.CourseVersionId));
        copies.Definitions.ShouldBeEmpty();
        copies.Commits.ShouldBe(0);
    }

    [Fact]
    public async Task A_definition_without_a_claim_check_is_refused_by_its_name_and_nothing_read()
    {
        var published = Publish(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            80,
            3,
            [TestDefinitionEvents.SingleChoice("Erste Frage")]) with
        { Questions = null! };

        var refused = await Should.ThrowAsync<GuardException>(() => Consumer().HandleAsync(
            published,
            TestContext.Current.CancellationToken));

        refused.ParamName.ShouldBe(nameof(TestDefinitionPublishedV2.Questions));
        claimChecks.Reads.ShouldBeEmpty();
        copies.Definitions.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("empty course id", nameof(TestDefinitionPublishedV2.CourseId))]
    [InlineData("empty course version id", nameof(TestDefinitionPublishedV2.CourseVersionId))]
    [InlineData("passing score 101", nameof(TestDefinitionPublishedV2.PassingScorePercent))]
    [InlineData("max attempts 0", nameof(TestDefinitionPublishedV2.MaxAttempts))]
    public async Task A_definition_whose_event_breaks_a_rule_is_refused_by_the_field_it_breaks_before_anything_is_read(
        string malformation,
        string field)
    {
        var wellFormed = Publish(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            80,
            3,
            [TestDefinitionEvents.SingleChoice("Erste Frage")]);
        var malformed = malformation switch
        {
            "empty course id" => wellFormed with { CourseId = Guid.Empty },
            "empty course version id" => wellFormed with { CourseVersionId = Guid.Empty },
            "passing score 101" => wellFormed with { PassingScorePercent = 101 },
            "max attempts 0" => wellFormed with { MaxAttempts = 0 },
            _ => throw new InvalidOperationException($"{malformation} is no malformation this test knows."),
        };

        var refused = await Should.ThrowAsync<GuardException>(() => Consumer().HandleAsync(
            malformed,
            TestContext.Current.CancellationToken));

        refused.ParamName.ShouldBe(field);
        claimChecks.Reads.ShouldBeEmpty();
        copies.Definitions.ShouldBeEmpty();
        copies.Commits.ShouldBe(0);
    }

    [Theory]
    [InlineData("no questions", nameof(TestDefinitionContentV1.Questions))]
    [InlineData("a duplicate question id", nameof(TestQuestionV1.QuestionId))]
    [InlineData("an empty chapter id", nameof(TestQuestionV1.ChapterId))]
    [InlineData("a blank question text", nameof(TestQuestionV1.Text))]
    [InlineData("an unknown question type", nameof(TestQuestionV1.Type))]
    [InlineData("a question without options", nameof(TestQuestionV1.Options))]
    [InlineData("a duplicate option id", nameof(AnswerOptionV1.AnswerOptionId))]
    [InlineData("an option without text", nameof(AnswerOptionV1.Text))]
    [InlineData("an option with blank text", nameof(AnswerOptionV1.Text))]
    [InlineData("single choice with two correct options", nameof(AnswerOptionV1.IsCorrect))]
    [InlineData("multiple choice with no correct option", nameof(AnswerOptionV1.IsCorrect))]
    public async Task A_definition_whose_questions_break_a_rule_is_refused_by_the_field_it_breaks(
        string malformation,
        string field)
    {
        var courseVersionId = Guid.CreateVersion7();

        var refused = await Should.ThrowAsync<GuardException>(() =>
            Consumer().HandleAsync(
                Publish(Guid.CreateVersion7(), courseVersionId, 80, 3, Malformed(malformation)),
                TestContext.Current.CancellationToken));

        refused.ParamName.ShouldBe(field);
        copies.Definitions.ShouldBeEmpty();
        copies.Commits.ShouldBe(0);
    }

    private static List<TestQuestionV1> Malformed(string malformation)
    {
        var single = TestDefinitionEvents.SingleChoice("Ist Händewaschen Pflicht?");
        var multiple = TestDefinitionEvents.MultipleChoice("Was gehört zur Schutzkleidung?");
        return malformation switch
        {
            "no questions" => [],
            "a duplicate question id" => [single, multiple with { QuestionId = single.QuestionId }],
            "an empty chapter id" => [single, multiple with { ChapterId = Guid.Empty }],
            "a blank question text" => [single, multiple with { Text = "  " }],
            "an unknown question type" => [single, multiple with { Type = (QuestionTypeV1)7 }],
            "a question without options" => [single, multiple with { Options = [] }],
            "a duplicate option id" => [single, multiple with { Options = [multiple.Options[0], multiple.Options[1] with { AnswerOptionId = multiple.Options[0].AnswerOptionId }] }],
            "an option without text" => [single, multiple with { Options = [multiple.Options[0], multiple.Options[1] with { Text = null! }, multiple.Options[2]] }],
            "an option with blank text" => [single, multiple with { Options = [multiple.Options[0], multiple.Options[1] with { Text = "  " }, multiple.Options[2]] }],
            "single choice with two correct options" => [single with { Options = [single.Options[0], single.Options[1] with { IsCorrect = true }] }, multiple],
            "multiple choice with no correct option" => [single, multiple with { Options = [.. multiple.Options.Select(option => option with { IsCorrect = false })] }],
            _ => throw new InvalidOperationException($"{malformation} is no malformation this test knows."),
        };
    }

    private TestDefinitionPublishedV2Consumer Consumer() => new(copies, copies, claimChecks);

    /// <summary>Editorial's release of the test: its document served behind a URL valid for 15 minutes, and V2 naming it.</summary>
    private TestDefinitionPublishedV2 Publish(
        Guid courseId,
        Guid courseVersionId,
        int passingScorePercent,
        int maxAttempts,
        IReadOnlyList<TestQuestionV1> questions)
    {
        var document = ContentDocuments.Serialize(new TestDefinitionContentV1(courseVersionId, questions));
        var release = TestDefinitionEvents.Release(document, Valid);
        claimChecks.Serve(release.ReadUrl, document);
        return TestDefinitionEvents.PublishedV2(courseId, courseVersionId, passingScorePercent, maxAttempts, release);
    }
}

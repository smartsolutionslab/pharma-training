using System.Text.RegularExpressions;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Contracts.Assessment;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.ReadModels;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.Consumers;

/// <summary>
/// Stores the test of a course version Editorial published, once, with the questions, options and solutions of its
/// <see cref="TestDefinitionContentV1"/> document, read through its claim check into Assessment's own copy,
/// <c>course-versions/{version}/test-definition-{sha256}.json</c> (#547, docs/adr/0054): what an attempt is scored against.
/// A published version never changes, so a version already stored means its event was handled, whatever the event's
/// identifier: a second delivery, a republish or a release with a new URL changes nothing and reads nothing
/// (docs/adr/0019). The primary key backs the check: of two deliveries racing, the loser's insert fails and its retry
/// finds the row. A claim check that expired before Assessment copied the document asks Editorial for a new release with
/// <see cref="AssessmentTestDefinitionRequestedV1"/> and stores nothing. The document carries the solutions and is never logged.
/// </summary>
public sealed partial class TestDefinitionPublishedV2Consumer(
    ITestDefinitionCopies definitions,
    IAssessmentUnitOfWork unitOfWork,
    IClaimCheckReads claimChecks)
{
    private readonly ITestDefinitionCopies definitions = definitions;
    private readonly IAssessmentUnitOfWork unitOfWork = unitOfWork;
    private readonly IClaimCheckReads claimChecks = claimChecks;

    // Reading the claim check may copy the released document in one request and read the copy in another, each up to
    // the copy's network timeout (10 minutes), so the message gets 30 minutes instead of Wolverine's 60 seconds (#547).
    [ConsumerTimeout(30)]

    public async Task HandleAsync(
        TestDefinitionPublishedV2 message,
        CancellationToken cancellationToken)
    {
        // Refused here, each by its name, so a poison message dead-letters with a reason that says which field.
        Ensure.That(message).IsNotNull();
        Ensure.That(message.CourseId, nameof(message.CourseId)).IsNotEmpty();
        Ensure.That(message.CourseVersionId, nameof(message.CourseVersionId)).IsNotEmpty();
        Ensure.That(message.PassingScorePercent, nameof(message.PassingScorePercent)).InRange(0, 100);
        Ensure.That(message.MaxAttempts, nameof(message.MaxAttempts)).AtLeast(1);
        Ensure.That(message.Questions, nameof(message.Questions)).IsNotNull();
        Ensure.That(message.Questions.ReadUrl, nameof(message.Questions.ReadUrl)).IsNotNull();
        Ensure.That(
            message.Questions.Sha256,
            nameof(message.Questions.Sha256)).IsNotNull().Matches(Sha256(), "must be 64 lower-case hex characters.");

        if (await definitions.ExistsAsync(CourseVersionId.From(message.CourseVersionId), cancellationToken)) return;

        var read = await claimChecks.ReadAsync(
            new BlobUrl(message.Questions.ReadUrl, message.Questions.ExpiresAt),
            message.Questions.Sha256,
            BlobName.From($"course-versions/{message.CourseVersionId:D}/test-definition-{message.Questions.Sha256}.json"),
            cancellationToken);
        switch (read)
        {
            case ClaimCheckContent content:
                await StoreAsync(
                    message,
                    ContentDocuments.Deserialize<TestDefinitionContentV1>(content.Bytes.Span),
                    cancellationToken);
                break;
            case ClaimCheckExpired:
                await unitOfWork.PublishAsync(new AssessmentTestDefinitionRequestedV1(message.CourseVersionId));
                await unitOfWork.CommitAsync(cancellationToken);
                break;
        }
    }

    [GeneratedRegex("^[0-9a-f]{64}$", RegexOptions.CultureInvariant)]
    private static partial Regex Sha256();

    /// <summary>
    /// Editorial's publish invariants on the document, refused here each by its field's name, so a poison message
    /// dead-letters with a reason that says which: a definition that breaks one could never be passed.
    /// </summary>
    private static void Refuse(
        TestDefinitionPublishedV2 message,
        TestDefinitionContentV1 document)
    {
        Ensure.That(document).IsNotNull();
        Ensure.That(document.CourseVersionId.ToString(), nameof(document.CourseVersionId))
            .Satisfies(
                _ => document.CourseVersionId == message.CourseVersionId,
                $"must be the published version's, {message.CourseVersionId:D}.");
        Ensure.That(document.Questions, nameof(document.Questions)).IsNotNull();
        Ensure.That(document.Questions.Count, nameof(document.Questions)).AtLeast(1);

        HashSet<Guid> questionIds = [];
        foreach (var question in document.Questions)
        {
            Ensure.That(question, nameof(document.Questions)).IsNotNull();
            Refuse(question, questionIds);
        }
    }

    private static void Refuse(
        TestQuestionV1 question,
        HashSet<Guid> questionIds)
    {
        Ensure.That(question.QuestionId, nameof(question.QuestionId)).IsNotEmpty();
        Ensure.That(question.QuestionId.ToString(), nameof(question.QuestionId)).Satisfies(
            _ => questionIds.Add(question.QuestionId),
            "A question id may appear once in a test definition.");
        Ensure.That(question.ChapterId, nameof(question.ChapterId)).IsNotEmpty();
        Ensure.That(question.Text, nameof(question.Text)).IsNotNullOrWhiteSpace();
        // A number the converter accepts but the enum does not name would pass the count below as multiple choice.
        Ensure.That(question.Type.ToString(), nameof(question.Type)).Satisfies(
            _ => Enum.IsDefined(question.Type),
            "A question type is SingleChoice or MultipleChoice.");
        Ensure.That(question.Options, nameof(question.Options)).IsNotNull();
        Ensure.That(question.Options.Count, nameof(question.Options)).AtLeast(1);

        HashSet<Guid> optionIds = [];
        foreach (var option in question.Options)
        {
            Ensure.That(option, nameof(question.Options)).IsNotNull();
            Ensure.That(option.AnswerOptionId, nameof(option.AnswerOptionId)).IsNotEmpty();
            Ensure.That(option.AnswerOptionId.ToString(), nameof(option.AnswerOptionId)).Satisfies(
                _ => optionIds.Add(option.AnswerOptionId),
                "An option id may appear once in its question.");
            Ensure.That(option.Text, nameof(option.Text)).IsNotNullOrWhiteSpace();
        }

        var correct = question.Options.Count(option => option.IsCorrect);
        if (question.Type == QuestionTypeV1.SingleChoice)
        {
            Ensure.That(correct, nameof(AnswerOptionV1.IsCorrect)).Satisfies(
                count => count == 1,
                "A single choice question has exactly one correct option.");
        }
        else
        {
            Ensure.That(correct, nameof(AnswerOptionV1.IsCorrect)).AtLeast(1);
        }
    }

    private static TestQuestionType TypeOf(QuestionTypeV1 type) => type switch
    {
        QuestionTypeV1.SingleChoice => TestQuestionType.SingleChoice,
        QuestionTypeV1.MultipleChoice => TestQuestionType.MultipleChoice,
        _ => throw new InvalidOperationException($"Question type {type} has no counterpart in Assessment; Refuse lets only defined values through."),
    };

    private async Task StoreAsync(
        TestDefinitionPublishedV2 message,
        TestDefinitionContentV1 document,
        CancellationToken cancellationToken)
    {
        Refuse(message, document);
        definitions.Add(new TestDefinitionCopy
        {
            CourseVersionId = message.CourseVersionId,
            CourseId = message.CourseId,
            PassingScorePercent = message.PassingScorePercent,
            MaxAttempts = message.MaxAttempts,
            Questions = [.. document.Questions.Select((question, index) => new TestQuestionCopy
            {
                CourseVersionId = message.CourseVersionId,
                QuestionId = question.QuestionId,
                Position = index + 1,
                ChapterId = question.ChapterId,
                Type = TypeOf(question.Type),
                Text = question.Text,
                Options = [.. question.Options.Select((option, position) => new TestOptionCopy
                {
                    CourseVersionId = message.CourseVersionId,
                    QuestionId = question.QuestionId,
                    OptionId = option.AnswerOptionId,
                    Position = position + 1,
                    Text = option.Text,
                    IsCorrect = option.IsCorrect,
                })],
            })],
        });
        await unitOfWork.CommitAsync(cancellationToken);
    }
}

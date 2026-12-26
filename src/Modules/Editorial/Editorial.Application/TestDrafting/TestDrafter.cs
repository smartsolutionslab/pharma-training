using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.AI;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.ModelCalls;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.TestDrafting;

/// <summary>
/// Drafts a course version's test with the model (ADR 0008). The model is asked for JSON of
/// <see cref="TestDraftAnswer"/>'s schema; its answer is untrusted input, read and checked here, and never applied
/// unless every check passes. Exceptions from the model's client are not caught: a broken provider is no expected failure.
/// </summary>
public static class TestDrafter
{
    public const string SchemaName = "test_draft";

    /// <summary>
    /// The answer's output tokens allowed per question asked for, so a runaway answer is cut off rather than billed in
    /// full. A sound question with four options is some 150 to 250 tokens of JSON, and gpt-5-mini counts its reasoning
    /// against the same limit, so 1,280 leaves ample room; at <see cref="QuestionCount.Maximum"/> questions it is 64,000,
    /// half the model's own output ceiling.
    /// </summary>
    public const int MaxOutputTokensPerQuestion = 1_280;

    private static readonly JsonSerializerOptions AnswerJson = ModelAnswers.StrictOptions(
        new JsonStringEnumConverter<TestDraftAnswerType>(namingPolicy: null, allowIntegerValues: false));

    private static readonly ChatResponseFormat ResponseFormat =
        ChatResponseFormat.ForJsonSchema<TestDraftAnswer>(
            AnswerJson,
            SchemaName,
            "The drafted questions of a course's test.");

    /// <summary>Asks the model for the draft and reads its answer into <see cref="TestDraftAnswer"/>, or reports it unreadable.</summary>
    public static async Task<Result<TestDraftAnswer>> AskAsync(
        IChatClient model,
        TestDraftRequest request,
        CancellationToken cancellationToken)
    {
        Ensure.That(model).IsNotNull();
        Ensure.That(request).IsNotNull();

        var options = new ChatOptions
        {
            ResponseFormat = ResponseFormat,
            MaxOutputTokens = request.Questions.Value * MaxOutputTokensPerQuestion,
        };
        var response = await model.GetResponseAsync(TestDraftPrompt.Messages(request), options, cancellationToken);
        return Read(response.Text);
    }

    /// <summary>
    /// The whole draft: the request from the version (refused before the model is called when it cannot be drafted),
    /// the model's answer, the drafted questions it maps onto and the chapters left out. A failure returns no questions at all.
    /// </summary>
    public static async Task<Result<TestDraft>> DraftAsync(
        IChatClient model,
        CourseVersion version,
        CancellationToken cancellationToken)
    {
        Ensure.That(model).IsNotNull();
        Ensure.That(version).IsNotNull();

        return TestDraftRequest.For(version) switch
        {
            ApiError error => error,
            TestDraftRequest request => await DraftAsync(model, request, cancellationToken),
        };
    }

    private static async Task<Result<TestDraft>> DraftAsync(
        IChatClient model,
        TestDraftRequest request,
        CancellationToken cancellationToken) =>
        await AskAsync(model, request, cancellationToken) switch
        {
            ApiError error => error,
            TestDraftAnswer answer => Mapped(request, answer),
        };

    private static Result<TestDraft> Mapped(
        TestDraftRequest request,
        TestDraftAnswer answer) =>
        answer.ToDraftedQuestions(request) switch
        {
            ApiError error => error,
            IReadOnlyList<DraftedQuestion> questions => new TestDraft(
                questions,
                request.LeftOutChapters,
                request.TruncatedChapters),
        };

    private static Result<TestDraftAnswer> Read(string text)
    {
        if (ModelAnswers.Read<TestDraftAnswer>(text, AnswerJson, IsWhole) is not { } answer) return Unreadable();

        return answer;
    }

    /// <summary>No question and no option of the answer is null.</summary>
    private static bool IsWhole(TestDraftAnswer answer) =>
        !answer.Questions.Any(question => question is null || question.Options.Any(option => option is null));

    private static Result<TestDraftAnswer> Unreadable() =>
        CourseVersionFailures.AiTestDraftMalformed(TestDraftDefect.Unreadable);
}

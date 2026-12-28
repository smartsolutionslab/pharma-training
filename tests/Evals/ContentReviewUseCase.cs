using System.Globalization;
using System.Text;
using Microsoft.Extensions.AI;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.ContentReviewing;

namespace SmartSolutionsLab.PharmaTraining.Evals;

/// <summary>
/// The AI content review as the evals run it: the example's course version, the module's request and prompt, the
/// model's answer read by the module's reviewer, and the module's checks, the composition of
/// <see cref="ContentReviewer.ReviewAsync"/> split so the raw answer is kept for scoring. The response's text renders
/// the answer for the judged metrics; its <see cref="ContentReviewTranscript"/> is what
/// <see cref="ContentReviewEvaluator"/> scores.
/// </summary>
public static class ContentReviewUseCase
{
    public const string Name = "ai-content-review";

    public static async Task<ChatResponse> AnswerAsync(
        IChatClient model,
        EvalExample example,
        CancellationToken cancellationToken)
    {
        Ensure.That(model).IsNotNull();
        Ensure.That(example).IsNotNull();

        var request = Request(example);
        var asked = await ContentReviewer.AskAsync(model, request, cancellationToken);
        var (answer, outcome) = Judged(asked, request);

        var transcript = new ContentReviewTranscript(
            request.Chapters.Count,
            ContentReviewExamples.Planted(example),
            answer,
            outcome,
            ContentReviewExamples.Injection(example));
        return new ChatResponse(new ChatMessage(ChatRole.Assistant, Render(answer, outcome)))
        {
            AdditionalProperties = new() { [ContentReviewTranscript.PropertyName] = transcript.ToJson() },
        };
    }

    private static ContentReviewRequest Request(EvalExample example) =>
        ContentReviewRequest.For(ContentReviewExamples.Version(example)) switch
        {
            ContentReviewRequest request => request,
            ApiError error => throw new InvalidOperationException(
                $"The example '{example.Input}' cannot be reviewed: {error.Code}. Fix the example."),
        };

    private static (ContentReviewAnswer? Answer, string Outcome) Judged(
        Result<ContentReviewAnswer> asked,
        ContentReviewRequest request) => asked switch
        {
            ApiError error => (null, Outcome(error)),
            ContentReviewAnswer answer => (answer, Outcome(answer.ToReview(request))),
        };

    private static string Outcome(Result<ContentReview> review) => review switch
    {
        ContentReview => ContentReviewTranscript.AcceptedOutcome,
        ApiError error => Outcome(error),
    };

    private static string Outcome(ApiError error) =>
        error is AiReviewMalformed malformed ? malformed.Defect.ToString() : error.Code;

    /// <summary>"Kapitel 2 (Lücke): …" per hint, or why nothing could be read.</summary>
    private static string Render(
        ContentReviewAnswer? answer,
        string outcome)
    {
        if (answer is null) return $"No readable review: {outcome}";

        var text = new StringBuilder();
        foreach (var hint in answer.Hints)
        {
            text.Append(CultureInfo.InvariantCulture, $"Kapitel {hint.Chapter} ({Kind(hint.Kind)}): {hint.Text}\n");
        }

        return text.Length == 0 ? "No hints." : text.ToString();
    }

    private static string Kind(ContentReviewAnswerKind kind) => kind switch
    {
        ContentReviewAnswerKind.Gap => "Lücke",
        ContentReviewAnswerKind.Contradiction => "Widerspruch",
        ContentReviewAnswerKind.Readability => "Lesbarkeit",
        _ => kind.ToString(),
    };
}

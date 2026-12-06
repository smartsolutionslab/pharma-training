using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.AI.Evaluation;

namespace SmartSolutionsLab.PharmaTraining.Evals;

/// <summary>
/// The assistant's own metrics, from 1 to 5 and without a judge, scored from the <see cref="AssistantTranscript"/> the
/// use case attaches: the agent counted the example's own text with its tool rather than guessing, and its answer names
/// that count, in digits. Only a count of that text is credited, its spacing aside: another text of as many words is
/// not the example's. A response without a transcript, another use case's, gets none of them.
/// </summary>
public sealed partial class AssistantEvaluator : IEvaluator
{
    public const string CountedWithTheToolMetricName = "Counted with the tool";

    public const string CountCorrectMetricName = "Count correct";

    private const double Lowest = 1;

    private const double Highest = 5;

    public IReadOnlyCollection<string> EvaluationMetricNames { get; } = [CountedWithTheToolMetricName, CountCorrectMetricName];

    public ValueTask<EvaluationResult> EvaluateAsync(
        IEnumerable<ChatMessage> messages,
        ChatResponse modelResponse,
        ChatConfiguration? chatConfiguration = null,
        IEnumerable<EvaluationContext>? additionalContext = null,
        CancellationToken cancellationToken = default)
    {
        Ensure.That(modelResponse).IsNotNull();

        if (modelResponse.AdditionalProperties?.TryGetValue(AssistantTranscript.PropertyName, out var value) != true
            || value is not string json
            || AssistantTranscript.FromJson(json) is not { } transcript)
        {
            return ValueTask.FromResult(new EvaluationResult());
        }

        var text = Words(transcript.Text);
        var counted = transcript.ToolCounts.Any(
            count => count.Count == transcript.Expected && Words(count.Text) == text);
        var named = Numbers().Matches(modelResponse.Text)
            .Select(match => match.Value)
            .Contains(transcript.Expected.ToString(CultureInfo.InvariantCulture));
        return ValueTask.FromResult(new EvaluationResult(
            new NumericMetric(
                CountedWithTheToolMetricName,
                counted ? Highest : Lowest,
                counted
                    ? $"The tool counted the text: {transcript.Expected}."
                    : $"The tool never counted the text's {transcript.Expected} words (it counted {Counts(transcript)})."),
            new NumericMetric(
                CountCorrectMetricName,
                counted && named ? Highest : Lowest,
                named
                    ? (counted ? $"The answer names the tool's count, {transcript.Expected}." : "The answer names the count, but the tool never counted it: a guess.")
                    : $"The answer does not name the count, {transcript.Expected}.")));
    }

    private static string Counts(AssistantTranscript transcript) =>
        transcript.ToolCounts.Count == 0
            ? "nothing"
            : string.Join(", ", transcript.ToolCounts.Select(count => $"{count.Count} in \"{count.Text}\""));

    /// <summary>
    /// The text's words, one space apart: the same text however the agent spaced it when it gave it to the tool.
    /// </summary>
    private static string Words(string text) =>
        string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    [GeneratedRegex(@"\d+", RegexOptions.CultureInvariant)]
    private static partial Regex Numbers();
}

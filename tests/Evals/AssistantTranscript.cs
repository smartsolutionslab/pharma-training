using System.Text.Json;

namespace SmartSolutionsLab.PharmaTraining.Evals;

/// <summary>
/// What the assistant was asked to count and what its tool counted, for <see cref="AssistantEvaluator"/>: the example's
/// text and its count, and every count the tool (<c>search_course_content</c>, as the evals answer it) returned while
/// the agent ran, with the text the agent gave the tool.
/// It travels as a JSON string in the response's additional properties under <see cref="PropertyName"/>, so the report
/// stores it without a type of its own.
/// </summary>
public sealed record AssistantTranscript(
    string Text,
    int Expected,
    IReadOnlyList<AssistantToolCount> ToolCounts)
{
    public const string PropertyName = "pharma.assistant";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public static AssistantTranscript? FromJson(string json) => JsonSerializer.Deserialize<AssistantTranscript>(
        json,
        Json);
}

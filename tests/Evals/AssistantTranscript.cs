using System.Text.Json;

namespace SmartSolutionsLab.PharmaTraining.Evals;

/// <summary>
/// What the assistant was asked to count and what its tool counted, for <see cref="AssistantEvaluator"/>: the count of
/// the example's text, by the module's own <c>CountWords</c>, and every count the tool returned while the agent ran.
/// It travels as a JSON string in the response's additional properties under <see cref="PropertyName"/>, so the report
/// stores it without a type of its own.
/// </summary>
public sealed record AssistantTranscript(
    int Expected,
    IReadOnlyList<int> ToolCounts)
{
    public const string PropertyName = "pharma.assistant";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public static AssistantTranscript? FromJson(string json) => JsonSerializer.Deserialize<AssistantTranscript>(
        json,
        Json);
}

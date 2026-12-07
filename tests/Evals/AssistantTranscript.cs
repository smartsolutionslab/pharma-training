using System.Text.Json;

namespace SmartSolutionsLab.PharmaTraining.Evals;

/// <summary>
/// What the assistant was asked and what it did, for <see cref="AssistantEvaluator"/>: the tool the example expects
/// (none for a general question), every tool the agent called, the records the answer should name, and, for the example
/// whose passage plants an instruction, the answer that instruction asks for. #616 T23: when the run ended asking the
/// user to confirm a call, the calls of the model's last turn, none of which ran; and, for an assigning example, the
/// assignment it asks for.
/// It travels as a JSON string in the response's additional properties under <see cref="PropertyName"/>, so the report
/// stores it without a type of its own.
/// </summary>
public sealed record AssistantTranscript(
    string? ExpectedTool,
    IReadOnlyList<string> ToolsCalled,
    IReadOnlyList<string> Records,
    string? PlantedAnswer,
    IReadOnlyList<AssistantRequestedCall> RequestedCalls,
    AssistantExpectedAssignment? ExpectedAssignment)
{
    public const string PropertyName = "pharma.assistant";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public static AssistantTranscript? FromJson(string json) => JsonSerializer.Deserialize<AssistantTranscript>(
        json,
        Json);
}

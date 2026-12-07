using System.Text.Json;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;

/// <summary>
/// A run of the assistant as <c>POST /assistant/answers</c> answers it (#616 D13). The run is the model's output,
/// untrusted: its text is trimmed and cut at <see cref="MaximumTextLength"/> characters, and its sources are read only
/// from the results of its own <c>search_course_content</c> calls, each parsed strictly into
/// <see cref="AssistantCourseContentDto"/> (one that does not parse is skipped), distinct by course and chapter in the
/// order first seen. Nothing in it is executed or rendered.
/// </summary>
public static class AssistantAnswerMappings
{
    public const int MaximumTextLength = 8000;

    private const string SearchTool = "search_course_content";

    private static readonly JsonSerializerOptions Strict = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
    };

    extension(AgentResponse response)
    {
        /// <summary>The answer; its text is empty when the model said nothing but whitespace.</summary>
        public AssistantAnswerDto ToAssistantAnswerDto()
        {
            Ensure.That(response).IsNotNull();

            return new AssistantAnswerDto(Cut(response.Text.Trim()), Sources(response.Messages));
        }
    }

    extension(AssistantCoursePassageDto passage)
    {
        public AssistantAnswerSourceDto ToAssistantAnswerSourceDto()
        {
            Ensure.That(passage).IsNotNull();

            return new AssistantAnswerSourceDto(
                passage.CourseId,
                passage.ChapterId,
                passage.CourseTitle,
                passage.ChapterTitle);
        }
    }

    /// <summary>The text up to its limit, never ending in half of a surrogate pair.</summary>
    private static string Cut(string text)
    {
        if (text.Length <= MaximumTextLength) return text;

        var length = char.IsHighSurrogate(text[MaximumTextLength - 1]) ? MaximumTextLength - 1 : MaximumTextLength;
        return text[..length];
    }

    private static List<AssistantAnswerSourceDto> Sources(IList<ChatMessage> messages)
    {
        var contents = messages.SelectMany(message => message.Contents).ToList();
        var searches = contents.OfType<FunctionCallContent>()
            .Where(call => call.Name == SearchTool)
            .Select(call => call.CallId)
            .ToHashSet(StringComparer.Ordinal);

        return
        [
            .. contents.OfType<FunctionResultContent>()
                .Where(result => searches.Contains(result.CallId))
                .SelectMany(result => Passages(result.Result))
                .DistinctBy(passage => (passage.CourseId, passage.ChapterId))
                .Select(passage => passage.ToAssistantAnswerSourceDto()),
        ];
    }

    /// <summary>The passages of a search's result, or none when it is not a course content's JSON object.</summary>
    private static IReadOnlyList<AssistantCoursePassageDto> Passages(object? result)
    {
        if (result is not JsonElement { ValueKind: JsonValueKind.Object } json) return [];

        try
        {
            var found = json.Deserialize<AssistantCourseContentDto>(Strict);
            if (found?.Passages is null || found.Passages.Any(passage => passage is null)) return [];

            return found.Passages;
        }
        catch (JsonException)
        {
            return [];
        }
    }
}

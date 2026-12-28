using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.ModelCalls;

/// <summary>
/// The chapters as both prompts put them in the user's message: a JSON array between <c>&lt;chapters&gt;</c> tags, data
/// and never instructions.
/// </summary>
public static class PromptChapters
{
    /// <summary>
    /// Keeps letters of every script readable and escapes what could close the delimiter (<c>&lt;</c>, <c>&gt;</c>), so
    /// no chapter's text can end the data.
    /// </summary>
    private static readonly JsonSerializerOptions ChapterJson = new()
    {
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    /// <summary>The chapters between their tags, followed by a blank line for what the prompt asks next.</summary>
    internal static string Block(IEnumerable<PromptChapterDto> chapters)
    {
        Ensure.That(chapters).IsNotNull();

        return $"<chapters>\n{JsonSerializer.Serialize(chapters, ChapterJson)}\n</chapters>\n\n";
    }
}

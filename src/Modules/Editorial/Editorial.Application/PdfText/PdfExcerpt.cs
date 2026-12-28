namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.PdfText;

/// <summary>
/// The part of a PDF chapter's extracted text the AI test draft and the AI content review send, and when it holds nothing
/// to send. Both decide it here, so they never drift apart again (#680): an excerpt that is empty or only whitespace is no
/// content, and its chapter is left out like a PDF without text.
/// </summary>
public static class PdfExcerpt
{
    /// <summary>The text up to <paramref name="length"/> characters, never ending in the first half of a surrogate pair.</summary>
    internal static string Cut(
        string text,
        int length)
    {
        Ensure.That(text).IsNotNull();
        Ensure.That(length).AtLeast(0);

        if (length >= text.Length) return text;

        if (length > 0 && char.IsHighSurrogate(text[length - 1]))
        {
            length--;
        }

        return text[..length];
    }

    /// <summary>Whether the excerpt holds nothing to send: it is empty or only whitespace.</summary>
    internal static bool IsBlank(string excerpt) => string.IsNullOrWhiteSpace(excerpt);
}

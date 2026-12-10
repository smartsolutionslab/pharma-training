namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.ModelCalls;

/// <summary>
/// Who pays for a PDF chapter's title out of a model call's characters. The two pipelines differ here by decision, not by
/// drift: the AI test draft counts every title with the text chapters (ADR 0008 D6), the AI content review charges a PDF's
/// title to that PDF's own share (ADR 0009 D4, "Differs from 0008 D6").
/// </summary>
public enum PdfTitles
{
    /// <summary>Every chapter's title is in the fixed part, with the text chapters; a PDF's share pays for its text alone.</summary>
    CountedWithTheTextChapters,

    /// <summary>Only the text chapters' titles are fixed; a PDF's share pays for its title and its text.</summary>
    PaidFromTheirPdfsShare,
}

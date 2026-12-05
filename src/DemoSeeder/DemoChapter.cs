namespace SmartSolutionsLab.PharmaTraining.DemoSeeder;

/// <summary>
/// A chapter and the questions tied to it: a text chapter (<paramref name="Text"/>), or a video chapter playing the media
/// item <paramref name="Video"/> names in the manifest. Exactly one of the two is set; questions are asked on text chapters.
/// </summary>
public sealed record DemoChapter(
    string Title,
    string? Text,
    string? Video,
    IReadOnlyList<DemoQuestion> Questions);

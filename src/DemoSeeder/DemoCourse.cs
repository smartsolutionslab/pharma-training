namespace SmartSolutionsLab.PharmaTraining.DemoSeeder;

/// <summary>
/// A course: its description (#503: required to submit), its first version's chapters and blueprint, and the chapters its
/// second version adds (none for a course with one version). <see cref="Thumbnail"/> names the manifest's image shown on
/// its card, set while a version is a draft; <see cref="Topic"/> is the topic group of a catalog course (#505), never sent
/// to the API, and null for the four courses of #457.
/// </summary>
public sealed record DemoCourse(
    string Title,
    string Description,
    IReadOnlyList<DemoChapter> Chapters,
    DemoBlueprint Blueprint,
    IReadOnlyList<DemoChapter> SecondVersionChapters)
{
    public string? Thumbnail { get; init; }

    public string? Topic { get; init; }
}

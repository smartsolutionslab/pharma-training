namespace SmartSolutionsLab.PharmaTraining.DemoSeeder;

/// <summary>
/// A course: its description (#503: required to submit), its first version's chapters and blueprint, and the chapters its
/// second version adds (none for a course with one version).
/// </summary>
public sealed record DemoCourse(
    string Title,
    string Description,
    IReadOnlyList<DemoChapter> Chapters,
    DemoBlueprint Blueprint,
    IReadOnlyList<DemoChapter> SecondVersionChapters);

namespace SmartSolutionsLab.PharmaTraining.Contracts.Editorial;

/// <summary>
/// The chapters of a published course version, the document <see cref="CourseVersionPublishedV3.Content"/> points at
/// (#547, docs/adr/0054); not an integration event, serialized once by Editorial with <see cref="ContentDocuments"/>.
/// </summary>
/// <param name="CourseVersionId">The published version.</param>
/// <param name="Chapters">The version's chapters, as <see cref="CourseVersionPublishedV2"/> carries them.</param>
public sealed record CourseVersionContentV1(
    Guid CourseVersionId,
    IReadOnlyList<CourseChapterV1> Chapters);

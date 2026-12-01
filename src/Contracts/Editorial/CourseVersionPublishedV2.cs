namespace SmartSolutionsLab.PharmaTraining.Contracts.Editorial;

/// <summary>
/// Editorial published a course version: <see cref="CourseVersionPublishedV1"/>'s payload with the course's description
/// after it (#503, docs/adr/0051). Published in the same unit of work right after V1, which stays unchanged for the
/// consumers that need nothing new; consumed by Catalog and Compliance. May be republished under a new event identifier
/// (docs/adr/0019): deduplicate on <c>CourseVersionId</c>.
/// </summary>
/// <param name="CourseId">The course the version belongs to.</param>
/// <param name="CourseVersionId">The published version.</param>
/// <param name="VersionNumber">The version's number within its course.</param>
/// <param name="Title">The course's title.</param>
/// <param name="ValidityMonths">How long a certificate for the course is valid.</param>
/// <param name="Chapters">The version's chapters, without questions.</param>
/// <param name="Description">The course's description, plain text of 1 to 500 characters; null for a version published before #503.</param>
public sealed record CourseVersionPublishedV2(
    Guid CourseId,
    Guid CourseVersionId,
    int VersionNumber,
    string Title,
    int ValidityMonths,
    IReadOnlyList<CourseChapterV1> Chapters,
    string? Description) : IntegrationEvent;

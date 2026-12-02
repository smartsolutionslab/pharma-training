namespace SmartSolutionsLab.PharmaTraining.Contracts.Editorial;

/// <summary>
/// Editorial published a course version: <see cref="CourseVersionPublishedV2"/>'s fields without its chapters, which
/// travel by claim check (#547, docs/adr/0054). Consumed by Catalog, Learning, Certification and Compliance. May be
/// republished or released again under a new event identifier and with a new URL (docs/adr/0019): deduplicate on
/// <c>CourseVersionId</c>.
/// </summary>
/// <param name="CourseId">The course the version belongs to.</param>
/// <param name="CourseVersionId">The published version.</param>
/// <param name="VersionNumber">The version's number within its course.</param>
/// <param name="Title">The course's title.</param>
/// <param name="ValidityMonths">How long a certificate for the course is valid.</param>
/// <param name="Description">The course's description, plain text of 1 to 500 characters; null for a version published before #503.</param>
/// <param name="Content">The claim check for the version's <see cref="CourseVersionContentV1"/> document.</param>
public sealed record CourseVersionPublishedV3(
    Guid CourseId,
    Guid CourseVersionId,
    int VersionNumber,
    string Title,
    int ValidityMonths,
    string? Description,
    ContentReleaseV1 Content) : IntegrationEvent;

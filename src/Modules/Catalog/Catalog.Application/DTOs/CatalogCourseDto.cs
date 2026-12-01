namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Application.DTOs;

/// <summary>
/// A course as the catalog lists it: its current version, without chapters, with that version's description and a
/// short-lived read URL on Catalog's copy of its thumbnail, null when it has none (docs/adr/0051).
/// </summary>
public sealed record CatalogCourseDto(
    Guid CourseId,
    Guid CourseVersionId,
    int VersionNumber,
    string Title,
    int ValidityMonths,
    string? Description,
    Uri? ThumbnailUrl);

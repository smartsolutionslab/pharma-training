namespace SmartSolutionsLab.PharmaTraining.Contracts.Catalog;

/// <summary>
/// Catalog holds no copy of a published version's content and its claim check expired (#547, docs/adr/0054): it asks
/// Editorial to release the version again with a fresh read URL. Consumed by Editorial alone.
/// </summary>
/// <param name="CourseVersionId">The published version whose content Catalog needs.</param>
public sealed record CatalogCourseVersionContentRequestedV1(Guid CourseVersionId) : IntegrationEvent;

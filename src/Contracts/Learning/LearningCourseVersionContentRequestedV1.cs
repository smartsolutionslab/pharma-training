namespace SmartSolutionsLab.PharmaTraining.Contracts.Learning;

/// <summary>
/// Learning holds no copy of a published version's content and its claim check expired (#547, docs/adr/0054): it asks
/// Editorial to release the version again with a fresh read URL. Consumed by Editorial alone.
/// </summary>
/// <param name="CourseVersionId">The published version whose content Learning needs.</param>
public sealed record LearningCourseVersionContentRequestedV1(Guid CourseVersionId) : IntegrationEvent;

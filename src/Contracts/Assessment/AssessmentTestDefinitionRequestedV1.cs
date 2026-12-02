namespace SmartSolutionsLab.PharmaTraining.Contracts.Assessment;

/// <summary>
/// Assessment holds no copy of a published version's test definition and its claim check expired (#547, docs/adr/0054):
/// it asks Editorial to release the version again with a fresh read URL. Consumed by Editorial alone.
/// </summary>
/// <param name="CourseVersionId">The published version whose test definition Assessment needs.</param>
public sealed record AssessmentTestDefinitionRequestedV1(Guid CourseVersionId) : IntegrationEvent;

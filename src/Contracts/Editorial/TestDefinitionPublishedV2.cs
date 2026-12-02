namespace SmartSolutionsLab.PharmaTraining.Contracts.Editorial;

/// <summary>
/// Editorial published the test of a course version: <see cref="TestDefinitionPublishedV1"/>'s fields without its
/// questions, which travel by claim check (#547, docs/adr/0054). Carries (a URL to) the solutions: consumed by Assessment
/// only, never by Catalog or the frontend. May be republished or released again under a new event identifier and with a
/// new URL (docs/adr/0019): deduplicate on <c>CourseVersionId</c>.
/// </summary>
/// <param name="CourseId">The course the version belongs to.</param>
/// <param name="CourseVersionId">The published version.</param>
/// <param name="PassingScorePercent">The score a learner needs to pass.</param>
/// <param name="MaxAttempts">How often a learner may attempt the test.</param>
/// <param name="Questions">The claim check for the version's <see cref="TestDefinitionContentV1"/> document.</param>
public sealed record TestDefinitionPublishedV2(
    Guid CourseId,
    Guid CourseVersionId,
    int PassingScorePercent,
    int MaxAttempts,
    ContentReleaseV1 Questions) : IntegrationEvent;

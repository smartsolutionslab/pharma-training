namespace SmartSolutionsLab.PharmaTraining.Contracts.Editorial;

/// <summary>
/// The questions of a published version's test, with their solutions, the document
/// <see cref="TestDefinitionPublishedV2.Questions"/> points at (#547, docs/adr/0054); not an integration event, serialized
/// once by Editorial with <see cref="ContentDocuments"/>. For Assessment only.
/// </summary>
/// <param name="CourseVersionId">The published version.</param>
/// <param name="Questions">The test's questions, as <see cref="TestDefinitionPublishedV1"/> carries them.</param>
public sealed record TestDefinitionContentV1(
    Guid CourseVersionId,
    IReadOnlyList<TestQuestionV1> Questions);

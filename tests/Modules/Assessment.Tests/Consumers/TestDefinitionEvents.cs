using SmartSolutionsLab.PharmaTraining.Contracts;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Tests.Consumers;

/// <summary>
/// Editorial's <see cref="TestDefinitionPublishedV1"/> and <see cref="TestDefinitionPublishedV2"/> as they arrive: published by
/// its unit of work, so they carry their metadata.
/// </summary>
internal static class TestDefinitionEvents
{
    private static readonly DateTimeOffset PublishedAt = new(2026, 11, 21, 9, 0, 0, TimeSpan.Zero);

    public static TestDefinitionPublishedV1 Published(
        Guid courseId,
        Guid courseVersionId,
        int passingScorePercent,
        int maxAttempts,
        IReadOnlyList<TestQuestionV1> questions) =>
        new(
            courseId,
            courseVersionId,
            passingScorePercent,
            maxAttempts,
            questions)
        { Metadata = new EventMetadata(Guid.CreateVersion7(), PublishedAt) };

    /// <summary>#547: test definition V2, whose questions travel by claim check (docs/adr/0054).</summary>
    public static TestDefinitionPublishedV2 PublishedV2(
        Guid courseId,
        Guid courseVersionId,
        int passingScorePercent,
        int maxAttempts,
        ContentReleaseV1 questions) =>
        new(
            courseId,
            courseVersionId,
            passingScorePercent,
            maxAttempts,
            questions)
        { Metadata = new EventMetadata(Guid.CreateVersion7(), PublishedAt) };

    /// <summary>The claim check Editorial releases for <paramref name="document"/>: its hash and a read URL of its own, until <paramref name="expiresAt"/>.</summary>
    public static ContentReleaseV1 Release(
        byte[] document,
        DateTimeOffset expiresAt) =>
        new(
            ContentDocuments.Sha256Of(document),
            new Uri($"https://storage.example/editorial-blobs/test-definition-{Guid.CreateVersion7():N}.json?sig=signed"),
            expiresAt);

    /// <summary>A single choice question whose first option is the right one.</summary>
    public static TestQuestionV1 SingleChoice(string text) =>
        new(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            QuestionTypeV1.SingleChoice,
            text,
            [Option("Ja", true), Option("Nein", false)]);

    /// <summary>A multiple choice question whose first two options are right and whose third is wrong.</summary>
    public static TestQuestionV1 MultipleChoice(string text) =>
        new(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            QuestionTypeV1.MultipleChoice,
            text,
            [Option("Handschuhe", true), Option("Kittel", true), Option("Schmuck", false)]);

    public static AnswerOptionV1 Option(
        string text,
        bool isCorrect) => new(Guid.CreateVersion7(), text, isCorrect);
}

using Aspire.Hosting.Testing;
using System.Text.Json;
using JasperFx;
using Marten;
using Microsoft.Extensions.Configuration;
using Npgsql;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// Assessment's side of the tests: Editorial's <c>TestDefinitionPublishedV2</c> and Learning's <c>ContentCompletedV1</c>
/// sent as their Wolverine sends them, the definition's questions written to Editorial's container as its
/// <c>TestDefinitionContentV1</c> document behind a read URL, as Editorial releases them (#547), the barrier that
/// Assessment's inbox handled them, and Assessment's own tables and event store read directly.
/// </summary>
internal static class AssessmentDatabase
{
    public const string DefinitionType = "SmartSolutionsLab.PharmaTraining.Contracts.Editorial.TestDefinitionPublishedV2";

    public const string CompletedType = "SmartSolutionsLab.PharmaTraining.Contracts.Learning.ContentCompletedV1";

    private static readonly TimeSpan ResourceTimeout = TimeSpan.FromMinutes(2);

    /// <summary>The test of a new course version: a single choice question, then a multiple choice one, in the order Editorial lists them.</summary>
    public static SentDefinition Definition(Guid courseVersionId) =>
        new(
            Guid.CreateVersion7(),
            courseVersionId,
            80,
            3,
            [
                new SentQuestion(
                    Guid.CreateVersion7(),
                    Guid.CreateVersion7(),
                    "SingleChoice",
                    "Ist Händewaschen vor dem Herstellen Pflicht?",
                    [new SentOption(
                        Guid.CreateVersion7(),
                        "Ja",
                        true), new SentOption(
                        Guid.CreateVersion7(),
                        "Nein",
                        false)]),
                new SentQuestion(
                    Guid.CreateVersion7(),
                    Guid.CreateVersion7(),
                    "MultipleChoice",
                    "Was gehört zur Schutzkleidung?",
                    [new SentOption(
                        Guid.CreateVersion7(),
                        "Handschuhe",
                        true), new SentOption(
                        Guid.CreateVersion7(),
                        "Kittel",
                        true), new SentOption(
                        Guid.CreateVersion7(),
                        "Schmuck",
                        false)]),
            ],
            NewMetadata());

    /// <summary>A learner completed the content of a new session of a course version.</summary>
    public static SentCompletion Completed(Guid courseVersionId) =>
        new(Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), courseVersionId, NewMetadata());

    /// <summary>The person completed the content of a new session of a course version: their examination opens.</summary>
    public static SentCompletion Completed(
        Guid courseVersionId,
        Guid personId) =>
        new(Guid.CreateVersion7(), personId, Guid.CreateVersion7(), courseVersionId, NewMetadata());

    /// <summary>Sends the event under a new envelope id and waits until Assessment's inbox has handled it.</summary>
    public static async Task DeliverAsync<T>(
        AspireFixture aspire,
        string type,
        T message,
        CancellationToken cancellationToken)
    {
        var messageId = Guid.CreateVersion7();
        await Broker.SendAsync(aspire, type, message, messageId, cancellationToken);
        await WaitUntilHandledAsync(aspire, messageId, cancellationToken);
    }

    /// <summary>
    /// Releases the definition as Editorial does (#547): its questions as a <c>TestDefinitionContentV1</c> document written
    /// to Editorial's container under its hash, a read URL signed on it for the longest lifetime, and
    /// <c>TestDefinitionPublishedV2</c> carrying that claim check sent under a new envelope id; then waits until
    /// Assessment's inbox has handled it.
    /// </summary>
    public static async Task DeliverAsync(
        AspireFixture aspire,
        SentDefinition definition,
        CancellationToken cancellationToken)
    {
        Ensure.That(definition).IsNotNull();

        var questions = await ReleaseAsync(aspire, definition, cancellationToken);
        await DeliverAsync(
            aspire,
            DefinitionType,
            new SentDefinitionV2(
                definition.CourseId,
                definition.CourseVersionId,
                definition.PassingScorePercent,
                definition.MaxAttempts,
                questions,
                definition.Metadata),
            cancellationToken);
    }

    /// <summary>
    /// The barrier: Assessment's durable inbox marks the envelope handled once its consumer is done with it. A later
    /// message is no barrier, since a listener handles its messages in parallel.
    /// </summary>
    public static Task WaitUntilHandledAsync(
        AspireFixture aspire,
        Guid messageId,
        CancellationToken cancellationToken) =>
        InboxWait.WaitUntilHandledAsync(aspire, "assessment", messageId, cancellationToken);

    /// <summary>
    /// Appends an <c>ExaminationExhausted</c> to the examination's stream in Assessment's event store, as three failed
    /// attempts would have, at <paramref name="exhaustedAt"/>.
    /// </summary>
    public static async Task PlantExhaustionAsync(
        AspireFixture aspire,
        Guid stream,
        SentCompletion completed,
        DateTimeOffset exhaustedAt,
        CancellationToken cancellationToken)
    {
        var connectionString = await aspire.App.GetConnectionStringAsync("assessment-database", cancellationToken)
            ?? throw new InvalidOperationException("Assessment's database has no connection string.");
        await using var store = DocumentStore.For(options =>
        {
            options.Connection(connectionString);
            options.DatabaseSchemaName = "assessment";
            options.Events.DatabaseSchemaName = "assessment";
            options.AutoCreateSchemaObjects = AutoCreate.None;
            options.UseSystemTextJsonForSerialization();
            options.Events.MapEventType<PlantedExaminationExhausted>("examination_exhausted");
        });
        await using var session = store.LightweightSession();
        session.Events.Append(
            stream,
            new PlantedExaminationExhausted(
                stream,
                completed.SessionId,
                completed.PersonId,
                completed.CourseVersionId,
                [Guid.CreateVersion7()],
                exhaustedAt));
        await session.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Appends the <c>AttemptSubmitted</c> of <paramref name="attempt"/>, failed as the examination's attempt before it, and
    /// the <c>ExaminationExhausted</c> it leads to, with no markers and no announcements (#307), as a revision whose submit
    /// announced in a second transaction could leave them.
    /// </summary>
    public static async Task PlantLockAsync(
        AspireFixture aspire,
        Guid stream,
        SentCompletion completed,
        Guid attempt,
        IReadOnlyList<Guid> failedChapters,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(aspire, cancellationToken);
        await using var command = new NpgsqlCommand(
            "select data::text from assessment.mt_events where stream_id = @stream and type = 'attempt_submitted' order by version desc limit 1",
            connection);
        command.Parameters.AddWithValue("stream", stream);
        var stored = (string)(await command.ExecuteScalarAsync(cancellationToken) ?? throw new InvalidOperationException($"Stream {stream} holds no submitted attempt to plant another like."));
        var failed = JsonSerializer.Deserialize<PlantedAttemptSubmitted>(
            stored,
            JsonSerializerOptions.Web).ShouldNotBeNull();

        var connectionString = await aspire.App.GetConnectionStringAsync("assessment-database", cancellationToken)
            ?? throw new InvalidOperationException("Assessment's database has no connection string.");
        await using var store = DocumentStore.For(options =>
        {
            options.Connection(connectionString);
            options.DatabaseSchemaName = "assessment";
            options.Events.DatabaseSchemaName = "assessment";
            options.AutoCreateSchemaObjects = AutoCreate.None;
            options.UseSystemTextJsonForSerialization();
            options.Events.MapEventType<PlantedAttemptSubmitted>("attempt_submitted");
            options.Events.MapEventType<PlantedExaminationExhausted>("examination_exhausted");
        });
        await using var session = store.LightweightSession();
        var now = TimeProvider.System.GetUtcNow();
        session.Events.Append(
            stream,
            failed with { Attempt = attempt, SubmittedAt = now },
            new PlantedExaminationExhausted(
                stream,
                completed.SessionId,
                completed.PersonId,
                completed.CourseVersionId,
                failedChapters,
                now));
        await session.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Appends an <c>ExaminationPassed</c> to the examination's stream in Assessment's event store, with no marker and no
    /// announcement, as a crash between the submit's append and its outbox commit leaves it (#277); answers the stream
    /// version Marten stored it at.
    /// </summary>
    public static async Task<long> PlantPassAsync(
        AspireFixture aspire,
        PlantedExaminationPassed passed,
        CancellationToken cancellationToken)
    {
        Ensure.That(passed).IsNotNull();

        var connectionString = await aspire.App.GetConnectionStringAsync("assessment-database", cancellationToken)
            ?? throw new InvalidOperationException("Assessment's database has no connection string.");
        await using var store = DocumentStore.For(options =>
        {
            options.Connection(connectionString);
            options.DatabaseSchemaName = "assessment";
            options.Events.DatabaseSchemaName = "assessment";
            options.AutoCreateSchemaObjects = AutoCreate.None;
            options.UseSystemTextJsonForSerialization();
            options.Events.MapEventType<PlantedExaminationPassed>("examination_passed");
        });
        await using var session = store.LightweightSession();
        var planted = session.Events.Append(passed.Examination, passed).Events.ShouldHaveSingleItem();
        await session.SaveChangesAsync(cancellationToken);

        await using var connection = await OpenAsync(aspire, cancellationToken);
        await using var command = new NpgsqlCommand(
            "select version from assessment.mt_events where id = @id",
            connection);
        command.Parameters.AddWithValue("id", planted.Id);
        return (long)(await command.ExecuteScalarAsync(cancellationToken) ?? throw new InvalidOperationException($"Assessment's event store holds no event {planted.Id}."));
    }

    /// <summary>The stream version of the stream's only event of the stored type (<c>examination_passed</c>).</summary>
    public static async Task<long> StoredVersionAsync(
        AspireFixture aspire,
        Guid stream,
        string type,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(aspire, cancellationToken);
        await using var command = new NpgsqlCommand(
            "select version from assessment.mt_events where stream_id = @stream and type = @type",
            connection);
        command.Parameters.AddWithValue("stream", stream);
        command.Parameters.AddWithValue("type", type);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        List<long> versions = [];
        while (await reader.ReadAsync(cancellationToken))
        {
            versions.Add(reader.GetInt64(0));
        }

        return versions.ShouldHaveSingleItem($"stream {stream} should hold one {type}");
    }

    /// <summary>How many markers Assessment holds for the stored event at the stream's version (#277): one once it was announced.</summary>
    public static async Task<long> CountAnnouncedAsync(
        AspireFixture aspire,
        Guid stream,
        long version,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(aspire, cancellationToken);
        await using var command = new NpgsqlCommand(
            "select count(*) from assessment.announced_events where stream_id = @stream and stream_version = @version",
            connection);
        command.Parameters.AddWithValue("stream", stream);
        command.Parameters.AddWithValue("version", version);
        return (long)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    /// <summary>Deletes the completion's handled marker, as when the marker's commit failed on every retry (ADR 0012's window).</summary>
    public static async Task ForgetHandledAsync(
        AspireFixture aspire,
        Guid eventIdentifier,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(aspire, cancellationToken);
        await using var command = new NpgsqlCommand(
            "delete from assessment.handled_content_completions where event_identifier = @id",
            connection);
        command.Parameters.AddWithValue("id", eventIdentifier);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public static async Task<long> CountAsync(
        AspireFixture aspire,
        string query,
        Guid id,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(aspire, cancellationToken);
        await using var command = new NpgsqlCommand(query, connection);
        command.Parameters.AddWithValue("id", id);
        return (long)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    public static async Task<NpgsqlConnection> OpenAsync(
        AspireFixture aspire,
        CancellationToken cancellationToken)
    {
        var connectionString = await aspire.App.GetConnectionStringAsync("assessment-database", cancellationToken)
            ?? throw new InvalidOperationException("Assessment's database has no connection string.");
        var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        return connection;
    }

    /// <summary>Writes the definition's document to Editorial's container, as Editorial's publish does, and signs a read URL on it.</summary>
    private static async Task<ContentReleaseV1> ReleaseAsync(
        AspireFixture aspire,
        SentDefinition definition,
        CancellationToken cancellationToken)
    {
        var document = new TestDefinitionContentV1(
            definition.CourseVersionId,
            [.. definition.Questions.Select(question => new TestQuestionV1(
                question.QuestionId,
                question.ChapterId,
                Enum.Parse<QuestionTypeV1>(question.Type),
                question.Text,
                [.. question.Options.Select(option => new AnswerOptionV1(
                    option.AnswerOptionId,
                    option.Text,
                    option.IsCorrect))]))]);
        var bytes = ContentDocuments.Serialize(document);
        var sha256 = ContentDocuments.Sha256Of(bytes);
        var name = BlobName.From($"course-versions/{definition.CourseVersionId:D}/published/test-definition-{sha256}.json");

        var editorial = await EditorialBlobsAsync(aspire, cancellationToken);
        await new AzureBlobWrites(editorial).CreateAsync(
            name,
            BinaryData.FromBytes(bytes),
            "application/json",
            cancellationToken);
        var readUrl = await new AzureBlobUrls(editorial, TimeProvider.System).CreateReadUrlAsync(
            name,
            BlobUrlLifetime.From(BlobUrlLifetime.Maximum),
            BlobReadHeaders.Attachment("application/json"),
            cancellationToken);
        return new ContentReleaseV1(sha256, readUrl.Url, readUrl.ExpiresAt);
    }

    /// <summary>Editorial's container, configured as its service is configured.</summary>
    private static async Task<IConfiguration> EditorialBlobsAsync(
        AspireFixture aspire,
        CancellationToken cancellationToken)
    {
        const string Container = "editorial-blobs";
        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
        {
            timeout.CancelAfter(ResourceTimeout);
            await aspire.App.ResourceNotifications.WaitForResourceHealthyAsync(Container, timeout.Token);
        }

        var connectionString = await aspire.App.GetConnectionStringAsync(Container, cancellationToken)
            ?? throw new InvalidOperationException($"{Container} has no connection string.");
        return new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:blobs"] = connectionString })
            .Build();
    }

    private static EventMetadata NewMetadata() => new(Guid.CreateVersion7(), TimeProvider.System.GetUtcNow());

    public sealed record EventMetadata(
        Guid EventIdentifier,
        DateTimeOffset OccurredAt);

    public sealed record SentOption(
        Guid AnswerOptionId,
        string Text,
        bool IsCorrect);

    public sealed record SentQuestion(
        Guid QuestionId,
        Guid ChapterId,
        string Type,
        string Text,
        IReadOnlyList<SentOption> Options);

    /// <summary>A definition as the tests describe it; <see cref="DeliverAsync(AspireFixture, SentDefinition, CancellationToken)"/> releases its questions by claim check.</summary>
    public sealed record SentDefinition(
        Guid CourseId,
        Guid CourseVersionId,
        int PassingScorePercent,
        int MaxAttempts,
        IReadOnlyList<SentQuestion> Questions,
        EventMetadata Metadata);

    /// <summary><c>TestDefinitionPublishedV2</c> as Editorial's Wolverine sends it: the questions are the claim check of their document.</summary>
    public sealed record SentDefinitionV2(
        Guid CourseId,
        Guid CourseVersionId,
        int PassingScorePercent,
        int MaxAttempts,
        ContentReleaseV1 Questions,
        EventMetadata Metadata);

    public sealed record SentCompletion(
        Guid SessionId,
        Guid PersonId,
        Guid CourseId,
        Guid CourseVersionId,
        EventMetadata Metadata);
}

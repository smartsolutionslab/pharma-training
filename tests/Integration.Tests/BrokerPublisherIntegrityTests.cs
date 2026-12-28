using System.Text.Json;
using Aspire.Hosting.Testing;
using Azure.Messaging.ServiceBus;
using Npgsql;
using Wolverine;
using Wolverine.Runtime.Serialization;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// Which event may come through which topic (docs/adr/0053, replacing ADR 0011's D5 on RabbitMQ). Each topic carries one
/// event, and published, each service may send to its own module's events' topics alone; the message's type, which
/// Wolverine dispatches by, is still the sender's to choose. So Compliance dead-letters, without retrying, an event that did
/// not arrive through its own topic: a course version sent through Organisation's <c>MembershipStartedV1</c> topic, to which
/// Compliance subscribes, is never stored. The emulator checks no role, so these tests send as anyone may there; what the
/// roles add in Azure is pinned in the published Bicep (<see cref="AppHostServiceBusTests"/>). What Wolverine's own mapping
/// could not survive (an unreadable header, a NUL a publisher chose) is dead-lettered and the next event is still handled.
/// </summary>
[Trait("Module", "Compliance")]
public class BrokerPublisherIntegrityTests(AspireFixture aspire)
{
    private const string Contracts = "SmartSolutionsLab.PharmaTraining.Contracts.";

    private const string MembershipStarted = Contracts + "Organisation.MembershipStartedV1";

    private const string CourseVersionPublished = Contracts + "Editorial.CourseVersionPublishedV3";

    private const string Forged = "SmartSolutionsLab.PharmaTraining.Host.Messaging.ForgedPublisherException";

    // Long enough for a handled message; short of the minute Compliance's retries take before a dead letter, so a
    // dead letter within it was not retried.
    private static readonly TimeSpan WaitTimeout = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(250);

    [Fact]
    public async Task A_course_version_sent_through_the_membership_topic_is_dead_lettered_at_once_and_never_stored()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var courseVersion = await CourseVersionAsync(cancellationToken);
        var messageId = Guid.CreateVersion7();

        await PublishAsync(MembershipStarted, CourseVersionPublished, courseVersion, messageId, cancellationToken);

        var outcome = await OutcomeAsync(messageId, cancellationToken);
        outcome.ShouldBe(
            Outcome.DeadLettered(Forged),
            $"Compliance's inbox holds the forged course version {messageId} as {outcome}.");
        (await CourseVersionsAsync(courseVersion.CourseVersionId, cancellationToken)).ShouldBe(
            0,
            "Compliance stored the course version sent through the membership topic.");

        // Dead-lettered in Wolverine's table, where it is replayed from, never in the subscription's own dead-letter queue
        // (docs/adr/0053): the durable inbox completes the message on Service Bus before the check refuses it.
        await using var connection = await Broker.ConnectAsync(aspire, cancellationToken);
        var subscription = await connection.Administration.GetSubscriptionRuntimePropertiesAsync(
            Broker.Topic(MembershipStarted),
            "compliance",
            cancellationToken);
        subscription.Value.DeadLetterMessageCount.ShouldBe(
            0,
            "Compliance's subscription to the membership topic holds native dead letters.");
    }

    [Fact]
    public async Task An_event_through_its_own_topic_is_handled()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var started = MembershipStartedEvent();
        var messageId = Guid.CreateVersion7();

        await PublishAsync(MembershipStarted, MembershipStarted, started, messageId, cancellationToken);

        (await OutcomeAsync(messageId, cancellationToken)).ShouldBe(Outcome.Handled);
        (await MembersAsync(started.MembershipId, cancellationToken)).ShouldBe(1);
    }

    /// <summary>
    /// Wolverine handles a <c>scheduled-envelope</c> itself, outside the consumers' chains and so outside any middleware,
    /// by forwarding the envelope inside it to the destination that envelope names, a local queue among them. Only a
    /// module's integration event may come through Service Bus, so the wrapper is dead-lettered before it is handled.
    /// </summary>
    [Fact]
    public async Task A_course_version_wrapped_in_a_scheduled_envelope_is_never_stored()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var courseVersion = await CourseVersionAsync(cancellationToken);
        var inner = new Envelope
        {
            Id = Guid.CreateVersion7(),
            MessageType = CourseVersionPublished,
            ContentType = "application/json",
            Data = JsonSerializer.SerializeToUtf8Bytes(courseVersion, JsonSerializerOptions.Web),
            Destination = new Uri("local://durable/"),
        };
        var messageId = Guid.CreateVersion7();

        await PublishAsync(
            MembershipStarted,
            "scheduled-envelope",
            courseVersion,
            messageId,
            cancellationToken,
            outgoing =>
            {
                outgoing.Body = new BinaryData(EnvelopeSerializer.Serialize(inner));
                outgoing.ContentType = "binary/envelope";
            });

        var outcome = await OutcomeAsync(messageId, cancellationToken);
        outcome.State.ShouldStartWith(
            "dead-lettered",
            customMessage: $"Compliance's inbox holds the scheduled envelope {messageId} as {outcome}; Wolverine's own handler forwards what it carries.");
        // The wrapper's dead letter is the signal (#694): it is dead-lettered before Wolverine's own handler, which would
        // forward what it carries, ever runs, so a forward would have put the inner envelope in Compliance's inbox first.
        (await InboxHoldsAsync(inner.Id, cancellationToken)).ShouldBeFalse(
            $"Compliance's inbox holds the envelope {inner.Id} the scheduled envelope carried: Wolverine forwarded it.");
        (await CourseVersionsAsync(courseVersion.CourseVersionId, cancellationToken)).ShouldBe(
            0,
            "Compliance stored the course version forged inside a scheduled envelope.");
    }

    /// <summary>
    /// A <c>reply-uri</c> Wolverine's own mapping cannot read makes it throw before the envelope is received. Such an
    /// envelope could not be dead-lettered and would be tried again without end; it is refused like any other that is no
    /// plain integration event: dead-lettered, never handled.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("not a uri")]
    public async Task An_event_whose_reply_uri_wolverine_cannot_read_is_dead_lettered_and_never_stored(string? replyUri)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var started = MembershipStartedEvent();
        var messageId = Guid.CreateVersion7();

        await PublishAsync(
            MembershipStarted,
            MembershipStarted,
            started,
            messageId,
            cancellationToken,
            outgoing => outgoing.ApplicationProperties["reply-uri"] = replyUri);

        var outcome = await OutcomeAsync(messageId, cancellationToken);
        outcome.State.ShouldStartWith(
            "dead-lettered",
            customMessage: $"Compliance's inbox holds the membership {messageId} with the reply-uri {replyUri ?? "(null)"} as {outcome}.");
        (await MembersAsync(started.MembershipId, cancellationToken)).ShouldBe(
            0,
            $"Compliance stored the membership {started.MembershipId} with the reply-uri {replyUri ?? "(null)"}.");
    }

    /// <summary>
    /// A type that is a module's event name with a NUL after it (#230) would reach the inbox, where PostgreSQL refuses it
    /// (22021) and the listener stops. Refused like an unknown type, it is dead-lettered and the listener goes on.
    /// </summary>
    [Fact]
    public async Task An_event_whose_type_has_a_nul_is_dead_lettered_and_the_next_event_is_still_handled()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var poisoned = MembershipStartedEvent();
        var poisonedId = Guid.CreateVersion7();
        var next = MembershipStartedEvent();
        var nextId = Guid.CreateVersion7();

        await PublishAsync(MembershipStarted, MembershipStarted + "\0", poisoned, poisonedId, cancellationToken);
        await PublishAsync(MembershipStarted, MembershipStarted, next, nextId, cancellationToken);

        var nextOutcome = await OutcomeAsync(nextId, cancellationToken);
        var poisonedOutcome = await OutcomeAsync(poisonedId, cancellationToken);
        nextOutcome.ShouldBe(
            Outcome.Handled,
            $"Compliance's inbox holds the valid membership {nextId}, sent after one typed '{MembershipStarted}\\0' ({poisonedId}, {poisonedOutcome}), as {nextOutcome}: the listener stopped consuming.");
        (await MembersAsync(next.MembershipId, cancellationToken)).ShouldBe(
            1,
            $"Compliance did not store the valid membership {next.MembershipId} sent after the one typed with a NUL.");
        poisonedOutcome.State.ShouldStartWith(
            "dead-lettered",
            customMessage: $"Compliance's inbox holds the membership {poisonedId} typed '{MembershipStarted}\\0' as {poisonedOutcome}, not dead-lettered.");
        (await MembersAsync(poisoned.MembershipId, cancellationToken)).ShouldBe(
            0,
            $"Compliance stored the membership {poisoned.MembershipId} whose type has a NUL.");
    }

    /// <summary>
    /// #338: besides the type, a sender chooses the message's <c>CorrelationId</c> and <c>ReplyTo</c>, and application
    /// properties Wolverine reads into the envelope (<c>source</c>, <c>tenant-id</c>, <c>saga-id</c>) or keeps. A NUL in any
    /// of them must not reach a text column of the inbox or the dead letters, where PostgreSQL refuses it (22021) and the
    /// listener stops: the event is handled or dead-lettered, and the next one is handled.
    /// </summary>
    [Theory]
    [InlineData("correlation_id")]
    [InlineData("reply_to")]
    [InlineData("header:source")]
    [InlineData("header:tenant-id")]
    [InlineData("header:saga-id")]
    [InlineData("header:x-note")]
    public async Task An_event_with_a_nul_in_a_field_its_sender_chose_is_settled_and_the_next_event_is_still_handled(string field) =>
        await NulInSenderFieldAsync(field, MembershipStarted);

    /// <summary>
    /// The same NUL on an event that is dead-lettered (its type is no module's event): the dead letter's row holds what
    /// Wolverine read from the message (<c>source</c> among it), so it is where a NUL would reach a text column.
    /// </summary>
    [Theory]
    [InlineData("correlation_id")]
    [InlineData("reply_to")]
    [InlineData("header:source")]
    [InlineData("header:tenant-id")]
    [InlineData("header:saga-id")]
    [InlineData("header:x-note")]
    public async Task A_refused_event_with_a_nul_in_a_field_its_sender_chose_is_dead_lettered_and_the_next_event_is_still_handled(string field) =>
        await NulInSenderFieldAsync(field, Forged);

    /// <summary>
    /// #232: the dead letter's <c>source</c> column is text and takes the envelope's <c>Source</c>, read from the sender's
    /// <c>source</c> property. The guard escapes a NUL in it, so the dead letter is there to be found.
    /// </summary>
    [Fact]
    public async Task A_refused_event_with_a_nul_in_its_source_is_found_in_the_dead_letters()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var refused = MembershipStartedEvent();
        var refusedId = Guid.CreateVersion7();

        await PublishAsync(
            MembershipStarted,
            Forged,
            refused,
            refusedId,
            cancellationToken,
            outgoing => outgoing.ApplicationProperties["source"] = "pharma\0source");

        var outcome = await OutcomeAsync(refusedId, cancellationToken);
        outcome.State.ShouldStartWith(
            "dead-lettered",
            customMessage: $"The refused membership {refusedId} with a NUL in its source is not in wolverine_dead_letters, but {outcome}.");
        (await DeadLetterSourceAsync(refusedId, cancellationToken)).ShouldBe("pharma\\u0000source");
    }

    private async Task NulInSenderFieldAsync(
        string field,
        string type)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var poisoned = MembershipStartedEvent();
        var poisonedId = Guid.CreateVersion7();
        var next = MembershipStartedEvent();
        var nextId = Guid.CreateVersion7();
        var value = $"pharma\0{field}";

        await PublishAsync(MembershipStarted, type, poisoned, poisonedId, cancellationToken, outgoing =>
        {
            switch (field)
            {
                case "correlation_id":
                    outgoing.CorrelationId = value;
                    break;
                case "reply_to":
                    outgoing.ReplyTo = value;
                    break;
                default:
                    outgoing.ApplicationProperties[field["header:".Length..]] = value;
                    break;
            }
        });
        await PublishAsync(MembershipStarted, MembershipStarted, next, nextId, cancellationToken);

        var nextOutcome = await OutcomeAsync(nextId, cancellationToken);
        var poisonedOutcome = await OutcomeAsync(poisonedId, cancellationToken);
        nextOutcome.ShouldBe(
            Outcome.Handled,
            $"Compliance's inbox holds the valid membership {nextId}, sent after one with a NUL in {field} ({poisonedId}, {poisonedOutcome}), as {nextOutcome}: the listener stopped consuming.");
        poisonedOutcome.ShouldNotBe(
            Outcome.Pending,
            $"The membership {poisonedId} with a NUL in {field} was neither handled nor dead-lettered.");
    }


    private static StartedEvent MembershipStartedEvent() =>
        new(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            $"Ada Lovelace {Guid.CreateVersion7()}",
            "Pta",
            "Employee",
            TimeProvider.System.GetUtcNow(),
            NewMetadata());

    private static EventMetadata NewMetadata() => new(Guid.CreateVersion7(), TimeProvider.System.GetUtcNow());

    /// <summary>
    /// A course version as Editorial announces it in V3 (#547), with its chapters released by claim check, so the only
    /// thing that keeps Compliance from storing it is who sent it.
    /// </summary>
    private async Task<CourseVersionClaimChecks.Announcement> CourseVersionAsync(CancellationToken cancellationToken)
    {
        SentChapter[] chapters = [new SentChapter(
            Guid.CreateVersion7(),
            1,
            "Grundlagen",
            "Text",
            null,
            "# Grundlagen",
            null)];
        var metadata = NewMetadata();
        return await CourseVersionClaimChecks.AnnouncedAsync(
            aspire,
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            1,
            $"Gefälschte Kühlkette {Guid.CreateVersion7()}",
            24,
            null,
            chapters,
            metadata.EventIdentifier,
            metadata.OccurredAt,
            cancellationToken);
    }

    /// <summary>Sends the message through the topic of <paramref name="topicOf"/>, typed as given, as Wolverine would.</summary>
    private async Task PublishAsync<T>(
        string topicOf,
        string type,
        T message,
        Guid messageId,
        CancellationToken cancellationToken,
        Action<ServiceBusMessage>? configure = null)
    {
        await using var connection = await Broker.ConnectAsync(aspire, cancellationToken);
        await Broker.WaitForExchangeAsync(connection, topicOf, cancellationToken);
        await using var sender = connection.Client.CreateSender(Broker.Topic(topicOf));
        var outgoing = new ServiceBusMessage(JsonSerializer.SerializeToUtf8Bytes(message, JsonSerializerOptions.Web))
        {
            Subject = type,
            ContentType = "application/json",
            MessageId = messageId.ToString(),
        };
        configure?.Invoke(outgoing);
        await sender.SendMessageAsync(outgoing, cancellationToken);
    }

    /// <summary>What Compliance's inbox made of the envelope: handled, or dead-lettered with the exception's type.</summary>
    private async Task<Outcome> OutcomeAsync(
        Guid messageId,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenComplianceDatabaseAsync(cancellationToken);
        var started = TimeProvider.System.GetTimestamp();
        while (true)
        {
            await using (var deadLetter = new NpgsqlCommand(
                "select exception_type from wolverine.wolverine_dead_letters where id = @id",
                connection))
            {
                deadLetter.Parameters.AddWithValue("id", messageId);
                if (await deadLetter.ExecuteScalarAsync(cancellationToken) is string exception)
                {
                    return Outcome.DeadLettered(exception);
                }
            }

            await using (var incoming = new NpgsqlCommand(
                "select status from wolverine.wolverine_incoming_envelopes where id = @id",
                connection))
            {
                incoming.Parameters.AddWithValue("id", messageId);
                if (await incoming.ExecuteScalarAsync(cancellationToken) is "Handled") return Outcome.Handled;
            }

            if (TimeProvider.System.GetElapsedTime(started) >= WaitTimeout) return Outcome.Pending;

            await Task.Delay(PollInterval, cancellationToken);
        }
    }

    /// <summary>Whether Compliance's inbox holds the envelope at all, received, handled or dead-lettered.</summary>
    private async Task<bool> InboxHoldsAsync(
        Guid messageId,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenComplianceDatabaseAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            """
            select exists (select 1 from wolverine.wolverine_incoming_envelopes where id = @id)
                or exists (select 1 from wolverine.wolverine_dead_letters where id = @id)
            """,
            connection);
        command.Parameters.AddWithValue("id", messageId);
        return await command.ExecuteScalarAsync(cancellationToken) is true;
    }

    /// <summary>The source column of the envelope's dead letter in Compliance's database.</summary>
    private async Task<string?> DeadLetterSourceAsync(
        Guid messageId,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenComplianceDatabaseAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "select source from wolverine.wolverine_dead_letters where id = @id",
            connection);
        command.Parameters.AddWithValue("id", messageId);
        return await command.ExecuteScalarAsync(cancellationToken) as string;
    }

    private async Task<long> CourseVersionsAsync(
        Guid courseVersionId,
        CancellationToken cancellationToken) =>
        await CountAsync(
            "select count(*) from compliance.course_versions where id = @id",
            courseVersionId,
            cancellationToken);

    private async Task<long> MembersAsync(
        Guid membershipId,
        CancellationToken cancellationToken) =>
        await CountAsync("select count(*) from compliance.members where id = @id", membershipId, cancellationToken);

    private async Task<long> CountAsync(
        string query,
        Guid id,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenComplianceDatabaseAsync(cancellationToken);
        await using var command = new NpgsqlCommand(query, connection);
        command.Parameters.AddWithValue("id", id);
        return (long)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    private async Task<NpgsqlConnection> OpenComplianceDatabaseAsync(CancellationToken cancellationToken)
    {
        var connectionString = await aspire.App.GetConnectionStringAsync("compliance-database", cancellationToken)
            ?? throw new InvalidOperationException("Compliance's database has no connection string.");
        var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        return connection;
    }

    /// <summary>What became of an envelope in Compliance's inbox.</summary>
    private sealed record Outcome(string State)
    {
        public static Outcome Handled { get; } = new("Handled");

        public static Outcome Pending { get; } = new("neither handled nor dead-lettered");

        public static Outcome DeadLettered(string exception) => new($"dead-lettered with {exception}");
    }

    private sealed record EventMetadata(
        Guid EventIdentifier,
        DateTimeOffset OccurredAt);

    private sealed record StartedEvent(
        Guid MembershipId,
        Guid PersonId,
        Guid PharmacyId,
        string DisplayName,
        string JobFunction,
        string Role,
        DateTimeOffset StartedAt,
        EventMetadata Metadata);

    private sealed record SentChapter(
        Guid ChapterId,
        int Position,
        string Title,
        string Kind,
        int? VideoDurationSeconds,
        string? Text,
        string? File);
}

using System.Text.Json;
using Aspire.Hosting.Testing;
using Npgsql;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Persistence;
using Wolverine;
using Wolverine.Runtime.Serialization;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// The cutover from RabbitMQ (#532, docs/adr/0053): an event a service committed to its outbox before the switch is stored
/// with a RabbitMQ destination (<c>rabbitmq://exchange/&lt;event&gt;</c>), which no transport of the new hosts can deliver.
/// The MigrationRunner retargets every such envelope to the event's topic before the service starts, so it is sent through
/// Service Bus like any other, and nothing announced before the deploy is lost.
/// </summary>
[Trait("Module", "Organisation")]
public class RabbitMqOutboxCutoverTests(AspireFixture aspire)
{
    private const string Organisation = "organisation";

    private const string MembershipStarted = "SmartSolutionsLab.PharmaTraining.Contracts.Organisation.MembershipStartedV1";

    [Fact]
    public async Task An_event_left_in_the_outbox_for_rabbitmq_is_sent_through_its_topic_after_the_cutover()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var membershipId = Guid.CreateVersion7();
        await using var connection = await Broker.ConnectAsync(aspire, cancellationToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken);
        var queue = await Broker.BindQueueAsync(channel, MembershipStarted, cancellationToken);
        var id = await PlantAsync(membershipId, cancellationToken);

        var retargeted = await RabbitMqOutboxCutover.RetargetAsync(
            await AdministratorAsync(cancellationToken),
            cancellationToken);

        retargeted.ShouldBeGreaterThanOrEqualTo(1, "The cutover retargeted no envelope left for RabbitMQ.");
        var (messageId, _) = await Broker.ReceiveWithMessageIdAsync(
            channel,
            queue,
            body => body.TryGetProperty(
                "membershipId",
                out var started) && started.TryGetGuid(out var startedId) && startedId == membershipId,
            cancellationToken);
        messageId.ShouldBe(id);
    }

    [Fact]
    public async Task The_cutover_leaves_an_envelope_for_service_bus_as_it_is()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var administrator = await AdministratorAsync(cancellationToken);
        await RabbitMqOutboxCutover.RetargetAsync(administrator, cancellationToken);

        (await RabbitMqOutboxCutover.RetargetAsync(administrator, cancellationToken)).ShouldBe(
            0,
            "A second cutover found envelopes for RabbitMQ again.");
    }

    /// <summary>
    /// An outgoing envelope as Wolverine 6.67 stored one for RabbitMQ before the switch: owned by no node, so any service
    /// node recovers and sends it, with its destination on the exchange named after the event's full name.
    /// </summary>
    private async Task<Guid> PlantAsync(
        Guid membershipId,
        CancellationToken cancellationToken)
    {
        var destination = new Uri($"rabbitmq://exchange/{MembershipStarted}");
        var started = new
        {
            MembershipId = membershipId,
            PersonId = Guid.CreateVersion7(),
            PharmacyId = Guid.CreateVersion7(),
            DisplayName = $"Ada Lovelace {membershipId}",
            JobFunction = "Pta",
            Role = "Employee",
            StartedAt = TimeProvider.System.GetUtcNow(),
            Metadata = new { EventIdentifier = Guid.CreateVersion7(), OccurredAt = TimeProvider.System.GetUtcNow() },
        };
        var envelope = new Envelope
        {
            Id = Guid.CreateVersion7(),
            MessageType = MembershipStarted,
            ContentType = "application/json",
            Data = JsonSerializer.SerializeToUtf8Bytes(started, JsonSerializerOptions.Web),
            Destination = destination,
        };

        await using var database = await WolverineStorageRows.OpenAsync(aspire, Organisation, cancellationToken);
        await using var command = new NpgsqlCommand(
            """
            INSERT INTO wolverine.wolverine_outgoing_envelopes (id, owner_id, destination, deliver_by, body, attempts, message_type)
            VALUES (@id, 0, @destination, NULL, @body, 0, @type)
            """,
            database);
        command.Parameters.AddWithValue("id", envelope.Id);
        command.Parameters.AddWithValue("destination", destination.ToString());
        command.Parameters.AddWithValue("body", EnvelopeSerializer.Serialize(envelope));
        command.Parameters.AddWithValue("type", MembershipStarted);
        await command.ExecuteNonQueryAsync(cancellationToken);
        return envelope.Id;
    }

    /// <summary>Organisation's database as the administrator, as the MigrationRunner reaches it in run mode.</summary>
    private async Task<string> AdministratorAsync(CancellationToken cancellationToken) =>
        await aspire.App.GetConnectionStringAsync($"{Organisation}-database", cancellationToken)
            ?? throw new InvalidOperationException("Organisation's database has no connection string.");
}

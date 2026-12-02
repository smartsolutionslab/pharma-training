using Npgsql;

namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Persistence;

/// <summary>
/// The cutover from RabbitMQ to Azure Service Bus (#532, docs/adr/0053). An event a service committed to its outbox before
/// the switch is stored with a RabbitMQ destination, <c>rabbitmq://exchange/&lt;event's full name&gt;</c>, which no transport
/// of the new hosts can deliver. Before the service starts, the MigrationRunner retargets every such envelope to the event's
/// topic, <c>asb://topic/&lt;event's full name in lower case&gt;</c>, as Wolverine names it, so the service recovers and sends
/// it through Service Bus like any other. It is one statement, as the administrator, and does nothing once no envelope for
/// RabbitMQ is left. It is a backstop, not the cutover: the README's "Switch messaging from RabbitMQ to Service Bus" drains
/// the outboxes, the inboxes, the replayable dead letters and RabbitMQ before the deploy. An inbox row or dead letter
/// received from RabbitMQ is not retargeted: a new host refuses it as not having come through its event's topic, which is
/// why the procedure empties the inboxes and replays old dead letters first.
/// </summary>
public static class RabbitMqOutboxCutover
{
    private const string Retarget =
        """
        UPDATE wolverine.wolverine_outgoing_envelopes
           SET destination = 'asb://topic/' || pg_catalog.lower(pg_catalog.substr(destination, pg_catalog.length('rabbitmq://exchange/') + 1))
         WHERE destination LIKE 'rabbitmq://exchange/%'
        """;

    /// <summary>Retargets every outgoing envelope for a RabbitMQ exchange to its event's topic; answers how many.</summary>
    public static async Task<int> RetargetAsync(
        string administrator,
        CancellationToken cancellationToken)
    {
        Ensure.That(administrator, nameof(administrator)).IsNotNullOrWhiteSpace();

        await using var connection = new NpgsqlConnection(AdministratorSession.Pinned(administrator));
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(Retarget, connection);
        return await command.ExecuteNonQueryAsync(cancellationToken);
    }
}

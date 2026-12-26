using System.Net;
using System.Net.Http.Json;
using Aspire.Hosting.Testing;
using Npgsql;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// A gate in the organisation database counts only the sessions its test started (#561): the backends that wait for the
/// gate's own rows or keys and those behind them, or, behind a gate that locks a whole table, the backends that hold one
/// of the test's addresses. The foreign sessions here are the test's own too, placed on the lock before the count is
/// asked, so a count that takes them in fails every time: a session queued on a table the gate or the test's request
/// holds (<c>organisation."__EFMigrationsHistory"</c>, which only the migration runner writes, before the hosts start), and an invitation of another address waiting
/// at the same table gate. Nothing the sessions do is committed.
/// </summary>
[Collection(InvitationSenders.Name)]
[Trait("Module", "Organisation")]
public class OrganisationGateWaitersTests(AspireFixture aspire)
{
    private const string ShareMigrationHistory = "LOCK TABLE organisation.\"__EFMigrationsHistory\" IN SHARE MODE";

    private const string RowExclusiveMigrationHistory = "LOCK TABLE organisation.\"__EFMigrationsHistory\" IN ROW EXCLUSIVE MODE";

    private const string HoldPharmacy = "SELECT 1 FROM organisation.pharmacies WHERE id = @pharmacy FOR NO KEY UPDATE";

    private const string ShareIncomingEnvelopes = "LOCK TABLE wolverine.wolverine_incoming_envelopes IN ACCESS SHARE MODE";

    private const string HoldAddress = "SELECT pg_advisory_xact_lock(hashtextextended(@address, 0))";

    private const string InsertSender =
        "INSERT INTO organisation.invitation_senders (person_id, mail_day, mails_that_day) VALUES (@person, CURRENT_DATE, 1) ON CONFLICT (person_id) DO NOTHING";

    private const string InsertRecipient = "INSERT INTO organisation.invitation_recipients (id, last_mailed_at) VALUES (@recipient, '-infinity')";

    private static readonly Uri Pharmacies = new("/organisation/pharmacies", UriKind.Relative);

    private readonly OrganisationDatabase database = new(aspire);

    [Fact]
    public async Task A_pharmacy_gate_counts_its_own_waiter_not_a_session_queued_on_a_table_it_holds()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var connectionString = await ConnectionStringAsync(cancellationToken);
        var pharmacy = await RegisterAsync(cancellationToken);

        await using var gate = await LockPharmacyAndMigrationHistoryAsync(
            connectionString,
            pharmacy,
            cancellationToken);
        await using var own = await WaitingSession.StartAsync(
            connectionString,
            [],
            HoldPharmacy,
            Pharmacy(pharmacy),
            cancellationToken);
        await using var foreign = await WaitingSession.StartAsync(
            connectionString,
            [],
            ShareMigrationHistory,
            Nothing(),
            cancellationToken);
        await own.WaitUntilWaitingAsync(cancellationToken);
        await foreign.WaitUntilWaitingAsync(cancellationToken);

        await database.WaitUntilBlockedAsync(gate, 1, cancellationToken);

        await gate.CommitAsync(cancellationToken);
        await own.FinishAsync(cancellationToken);
        await foreign.FinishAsync(cancellationToken);
    }

    [Fact]
    public async Task A_pharmacy_gate_counts_its_own_waiter_not_a_session_queued_behind_its_waiter()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var connectionString = await ConnectionStringAsync(cancellationToken);
        var pharmacy = await RegisterAsync(cancellationToken);

        await using var gate = await database.LockPharmacyAsync(pharmacy, cancellationToken);
        await using var own = await WaitingSession.StartAsync(
            connectionString,
            [RowExclusiveMigrationHistory],
            HoldPharmacy,
            Pharmacy(pharmacy),
            cancellationToken);
        await own.WaitUntilWaitingAsync(cancellationToken);
        await using var foreign = await WaitingSession.StartAsync(
            connectionString,
            [],
            ShareMigrationHistory,
            Nothing(),
            cancellationToken);
        await foreign.WaitUntilWaitingAsync(cancellationToken);

        await database.WaitUntilBlockedAsync(gate, 1, cancellationToken);

        await gate.CommitAsync(cancellationToken);
        await own.FinishAsync(cancellationToken);
        await foreign.FinishAsync(cancellationToken);
    }

    [Fact]
    public async Task The_waiters_holding_incoming_envelopes_are_the_gates_own()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var connectionString = await ConnectionStringAsync(cancellationToken);
        var pharmacy = await RegisterAsync(cancellationToken);

        await using var gate = await LockPharmacyAndMigrationHistoryAsync(
            connectionString,
            pharmacy,
            cancellationToken);
        await using var own = await WaitingSession.StartAsync(
            connectionString,
            [ShareIncomingEnvelopes],
            HoldPharmacy,
            Pharmacy(pharmacy),
            cancellationToken);
        await using var foreign = await WaitingSession.StartAsync(
            connectionString,
            [ShareIncomingEnvelopes],
            ShareMigrationHistory,
            Nothing(),
            cancellationToken);
        await own.WaitUntilWaitingAsync(cancellationToken);
        await foreign.WaitUntilWaitingAsync(cancellationToken);

        (await database.WaitersHoldingIncomingEnvelopesAsync(gate, cancellationToken)).ShouldBe(1L);

        await gate.CommitAsync(cancellationToken);
        await own.FinishAsync(cancellationToken);
        await foreign.FinishAsync(cancellationToken);
    }

    [Fact]
    public async Task The_senders_gate_counts_the_invitations_of_its_addresses_not_another_senders()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var connectionString = await ConnectionStringAsync(cancellationToken);
        var first = Invitee();
        var second = Invitee();
        var another = Invitee();

        await using var gate = await database.LockInvitationSendersAsync(cancellationToken);
        await using var one = await StartSenderAsync(connectionString, first, cancellationToken);
        await using var other = await StartSenderAsync(connectionString, second, cancellationToken);
        await using var foreign = await StartSenderAsync(connectionString, another, cancellationToken);
        await one.WaitUntilWaitingAsync(cancellationToken);
        await other.WaitUntilWaitingAsync(cancellationToken);
        await foreign.WaitUntilWaitingAsync(cancellationToken);

        await database.WaitUntilBlockedAsync(gate, [first, second], 2, cancellationToken);

        await gate.CommitAsync(cancellationToken);
        await one.FinishAsync(cancellationToken);
        await other.FinishAsync(cancellationToken);
        await foreign.FinishAsync(cancellationToken);
    }

    [Fact]
    public async Task The_recipients_gate_counts_the_two_invitations_of_its_address_not_another_address()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var connectionString = await ConnectionStringAsync(cancellationToken);
        var address = Invitee();
        var another = Invitee();

        await using var gate = await database.LockInvitationRecipientsAsync(cancellationToken);
        await using var first = await StartRecipientAsync(connectionString, address, cancellationToken);
        await first.WaitUntilWaitingAsync(cancellationToken);
        await using var second = await WaitingSession.StartAsync(
            connectionString,
            [],
            HoldAddress,
            Address(address),
            cancellationToken);
        await using var foreign = await StartRecipientAsync(connectionString, another, cancellationToken);
        await second.WaitUntilWaitingAsync(cancellationToken);
        await foreign.WaitUntilWaitingAsync(cancellationToken);

        (await database.TryWaitUntilBlockedAsync(
            gate,
            [address],
            2,
            TimeSpan.FromSeconds(30),
            cancellationToken)).ShouldBeTrue();

        await gate.CommitAsync(cancellationToken);
        await first.FinishAsync(cancellationToken);
        await second.FinishAsync(cancellationToken);
        await foreign.FinishAsync(cancellationToken);
    }

    [Fact]
    public async Task The_recipients_gate_sees_no_waiter_of_its_address_while_only_another_address_waits()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var connectionString = await ConnectionStringAsync(cancellationToken);
        var address = Invitee();
        var another = Invitee();

        await using var gate = await database.LockInvitationRecipientsAsync(cancellationToken);
        await using var foreign = await StartRecipientAsync(connectionString, another, cancellationToken);
        await foreign.WaitUntilWaitingAsync(cancellationToken);

        (await database.TryWaitUntilBlockedAsync(
            gate,
            [address],
            1,
            TimeSpan.FromSeconds(2),
            cancellationToken)).ShouldBeFalse();

        await gate.CommitAsync(cancellationToken);
        await foreign.FinishAsync(cancellationToken);
    }

    /// <summary>
    /// What an invitation does before the senders' gate (ADR 0036): it holds its address's erasure key, then inserts its
    /// sender's row, here a person no one else has.
    /// </summary>
    private static Task<WaitingSession> StartSenderAsync(
        string connectionString,
        string address,
        CancellationToken cancellationToken) =>
        WaitingSession.StartAsync(
            connectionString,
            [HoldAddress],
            InsertSender,
            new Dictionary<string, object> { ["address"] = ErasureAddressKey(address), ["person"] = Guid.CreateVersion7() },
            cancellationToken);

    /// <summary>What an invitation of a new address does before the recipients' gate: it holds the address's erasure key, then inserts its recipient row.</summary>
    private static Task<WaitingSession> StartRecipientAsync(
        string connectionString,
        string address,
        CancellationToken cancellationToken) =>
        WaitingSession.StartAsync(
            connectionString,
            [HoldAddress],
            InsertRecipient,
            new Dictionary<string, object> { ["address"] = ErasureAddressKey(address), ["recipient"] = OrganisationDatabase.RecipientIdOf(address) },
            cancellationToken);

    /// <summary>A gate like <see cref="OrganisationDatabase.LockPharmacyAsync"/> on the pharmacy's row that also holds <c>organisation."__EFMigrationsHistory"</c> in ROW EXCLUSIVE mode.</summary>
    private static async Task<PharmacyLock> LockPharmacyAndMigrationHistoryAsync(
        string connectionString,
        Guid pharmacy,
        CancellationToken cancellationToken)
    {
        var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(connectionString) { Pooling = false }.ConnectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);
            var transaction = await connection.BeginTransactionAsync(cancellationToken);
            await using (var row = new NpgsqlCommand(
                "SELECT 1 FROM organisation.pharmacies WHERE id = @pharmacy FOR UPDATE",
                connection,
                transaction))
            {
                row.Parameters.AddWithValue("pharmacy", pharmacy);
                (await row.ExecuteScalarAsync(cancellationToken)).ShouldNotBeNull();
            }

            await using (var history = new NpgsqlCommand(RowExclusiveMigrationHistory, connection, transaction))
            {
                await history.ExecuteNonQueryAsync(cancellationToken);
            }

            return new PharmacyLock(connection, transaction);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    // The address's erasure key as ErasureLocks.AddressKey names it, by its recipient id.
    private static string ErasureAddressKey(string address) => $"organisation.erasure-address:{OrganisationDatabase.RecipientIdOf(address):D}";

    private static Dictionary<string, object> Pharmacy(Guid pharmacy) => new() { ["pharmacy"] = pharmacy };

    private static Dictionary<string, object> Address(string address) => new() { ["address"] = ErasureAddressKey(address) };

    private static Dictionary<string, object> Nothing() => [];

    private static string Invitee() => $"invitee-{Guid.CreateVersion7()}@example.com";

    private async Task<string> ConnectionStringAsync(CancellationToken cancellationToken) =>
        await aspire.App.GetConnectionStringAsync("organisation-database", cancellationToken)
            ?? throw new InvalidOperationException("The organisation database has no connection string.");

    private async Task<Guid> RegisterAsync(CancellationToken cancellationToken)
    {
        using var owner = await aspire.CreateHostClientAsync("owner");
        using var created = await owner.PostAsJsonAsync(
            Pharmacies,
            new { name = $"Apotheke {Guid.CreateVersion7()}", jobFunction = "Pharmacist" },
            cancellationToken);
        created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync(cancellationToken));
        return await created.Content.ReadFromJsonAsync<Guid>(cancellationToken);
    }
}

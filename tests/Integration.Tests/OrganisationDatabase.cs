using System.Buffers.Text;
using System.Text;
using System.Text.Json;
using Aspire.Hosting.Testing;
using Npgsql;
using NpgsqlTypes;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// The Organisation service's own database, read and written by the tests directly where the API cannot reach yet:
/// a second member of a pharmacy exists only once invitations can be accepted.
/// </summary>
internal sealed class OrganisationDatabase(AspireFixture aspire)
{
    private const string MailRequestType = "SmartSolutionsLab.PharmaTraining.Contracts.Organisation.InvitationMailRequestedV1";

    private const string ErasureConfirmationType = "SmartSolutionsLab.PharmaTraining.Contracts.Organisation.ErasureConfirmationMailRequestedV1";

    private const string NeverWaited = "the concurrent requests never waited for the gate";

    /// <summary>The link hashes of the membership aliased <c>m</c>, in hash order, as one array: empty when it keeps none.</summary>
    private const string LinkHashes = "array(SELECT l.token_hash FROM organisation.invitation_links l WHERE l.membership_id = m.id ORDER BY l.token_hash)";

    // Organisation's namespace for derived recipient ids (#265); it must match InvitationRecipientId's.
    private static readonly Guid RecipientNamespace = new("3f9c2a71-8d4e-4b06-a5e2-7c1d9b0f6e38");

    /// <summary>
    /// Seeds, fast and without the broker, the row accepting an invitation writes, for tests that are not about accepting;
    /// accepting itself is tested end to end in <see cref="OrganisationAcceptInvitationTests"/>. The row is the one the
    /// domain writes for an accepted invitation: the realm user's subject, name and address, no token, active since now.
    /// </summary>
    public async Task<Guid> SeedMemberAsync(
        Guid pharmacy,
        string user,
        string role,
        string jobFunction,
        CancellationToken cancellationToken)
    {
        using var claims = await ClaimsOfAsync(user);
        var membership = Guid.CreateVersion7();
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            """
            INSERT INTO organisation.memberships (id, pharmacy_id, email, invitation_expires_at, person_id, name, job_function, role, status, started_at, ended_at)
            VALUES (@id, @pharmacy, @email, NULL, @person, @name, @jobFunction, @role, 'Active', now(), NULL)
            """,
            connection);
        command.Parameters.AddWithValue("id", membership);
        command.Parameters.AddWithValue("pharmacy", pharmacy);
        // Trimmed and lower-cased, as EmailAddress.From writes it: the row must be one the domain could have written.
        command.Parameters.AddWithValue(
            "email",
            (claims.RootElement.GetProperty("email").GetString() ?? throw new InvalidOperationException($"{user} has no email.")).Trim().ToLowerInvariant());
        command.Parameters.AddWithValue(
            "person",
            Guid.Parse(claims.RootElement.GetProperty("sub").GetString() ?? throw new InvalidOperationException($"{user} has no subject.")));
        command.Parameters.AddWithValue(
            "name",
            claims.RootElement.GetProperty("name").GetString() ?? throw new InvalidOperationException($"{user} has no name."));
        command.Parameters.AddWithValue("jobFunction", jobFunction);
        command.Parameters.AddWithValue("role", role);
        (await command.ExecuteNonQueryAsync(cancellationToken)).ShouldBe(1);
        return membership;
    }

    /// <summary>
    /// Writes an invitation row by hand, past the aggregate, as a second writer would: what the database itself refuses
    /// is what these rows show. It expires 14 days from now unless <paramref name="expiresAt"/> says otherwise. No mail
    /// is requested for it, so nothing replaces the hash: a test that keeps the token can accept it. The row and its one
    /// link are written in one statement, so a link the database refuses leaves no row behind.
    /// </summary>
    public async Task<Guid> InsertInvitationAsync(
        Guid pharmacy,
        string email,
        string tokenHash,
        string status,
        CancellationToken cancellationToken,
        DateTimeOffset? expiresAt = null,
        string role = "Employee",
        string jobFunction = "Pta")
    {
        var membership = Guid.CreateVersion7();
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            """
            WITH membership AS (
                INSERT INTO organisation.memberships (id, pharmacy_id, email, invitation_expires_at, person_id, name, job_function, role, status, started_at, ended_at)
                VALUES (@id, @pharmacy, @email, coalesce(@expiresAt, now() + interval '14 days'), NULL, NULL, @jobFunction, @role, @status, NULL, NULL)
                RETURNING id)
            INSERT INTO organisation.invitation_links (membership_id, token_hash)
            SELECT id, @tokenHash FROM membership
            """,
            connection);
        command.Parameters.AddWithValue("id", membership);
        command.Parameters.AddWithValue("pharmacy", pharmacy);
        command.Parameters.AddWithValue("email", email);
        command.Parameters.AddWithValue("tokenHash", tokenHash);
        command.Parameters.AddWithValue("status", status);
        var npgsqlParameter = new NpgsqlParameter(
            "expiresAt",
            NpgsqlDbType.TimestampTz)
        { Value = expiresAt is { } at ? at.ToUniversalTime() : DBNull.Value };
        command.Parameters.Add(npgsqlParameter);
        command.Parameters.AddWithValue("jobFunction", jobFunction);
        command.Parameters.AddWithValue("role", role);
        (await command.ExecuteNonQueryAsync(cancellationToken)).ShouldBe(1);
        return membership;
    }

    /// <summary>
    /// Writes a membership row of a person by hand, past the aggregate, as a second writer would: <c>Active</c> since
    /// now, or <c>Ended</c> now, named <paramref name="name"/> with the role <paramref name="role"/>. What the database
    /// itself refuses is what these rows show.
    /// </summary>
    public async Task<Guid> InsertMembershipOfPersonAsync(
        Guid pharmacy,
        Guid person,
        string email,
        string status,
        CancellationToken cancellationToken,
        string name = "Anna Employee",
        string role = "Employee")
    {
        var membership = Guid.CreateVersion7();
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            """
            INSERT INTO organisation.memberships (id, pharmacy_id, email, invitation_expires_at, person_id, name, job_function, role, status, started_at, ended_at)
            VALUES (@id, @pharmacy, @email, NULL, @person, @name, 'Pta', @role, @status, now(), CASE WHEN @status = 'Ended' THEN now() END)
            """,
            connection);
        command.Parameters.AddWithValue("id", membership);
        command.Parameters.AddWithValue("pharmacy", pharmacy);
        command.Parameters.AddWithValue("email", email);
        command.Parameters.AddWithValue("person", person);
        command.Parameters.AddWithValue("status", status);
        command.Parameters.AddWithValue("name", name);
        command.Parameters.AddWithValue("role", role);
        (await command.ExecuteNonQueryAsync(cancellationToken)).ShouldBe(1);
        return membership;
    }

    /// <summary>
    /// Clears the membership's mailed mark, as if its version had never been mailed, so a mail request that reaches the
    /// consumer afterwards issues a link and mails it instead of being skipped as already mailed.
    /// </summary>
    public async Task ClearInvitationMailedAsync(
        Guid membership,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "UPDATE organisation.memberships SET invitation_mailed_for = NULL WHERE id = @id",
            connection);
        command.Parameters.AddWithValue("id", membership);
        (await command.ExecuteNonQueryAsync(cancellationToken)).ShouldBe(1, $"There is no membership {membership}.");
    }

    /// <summary>
    /// Writes one more link of the membership's current version by hand, past the aggregate, as a run of the mail
    /// consumer whose mail may be out leaves it: the hash alone, as the table keeps it.
    /// </summary>
    public async Task InsertInvitationLinkAsync(
        Guid membership,
        string tokenHash,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "INSERT INTO organisation.invitation_links (membership_id, token_hash) VALUES (@membership, @tokenHash)",
            connection);
        command.Parameters.AddWithValue("membership", membership);
        command.Parameters.AddWithValue("tokenHash", tokenHash);
        (await command.ExecuteNonQueryAsync(cancellationToken)).ShouldBe(1);
    }

    /// <summary>
    /// Time travel for the renew cooldown: moves the instant the membership's newest invitation mail was requested
    /// back by the span given, as if that request had been made so much earlier. The recipient cooldown of the
    /// membership's stored address (#265) moves back by the same span, since that mail was the address's too: its row,
    /// if it has one (an invitation a test inserted directly has none).
    /// </summary>
    public async Task MoveInvitationRequestBackAsync(
        Guid membership,
        TimeSpan by,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        string email;
        await using (var command = new NpgsqlCommand(
            "UPDATE organisation.memberships SET invitation_requested_at = invitation_requested_at - @by WHERE id = @id AND invitation_requested_at IS NOT NULL RETURNING email",
            connection))
        {
            command.Parameters.AddWithValue("id", membership);
            command.Parameters.AddWithValue("by", by);
            var returned = await command.ExecuteScalarAsync(cancellationToken);
            returned.ShouldNotBeNull($"There is no membership {membership} whose invitation mail was requested.");
            email = (string)returned;
        }

        await using var recipient = new NpgsqlCommand(
            "UPDATE organisation.invitation_recipients SET last_mailed_at = last_mailed_at - @by WHERE id = @id",
            connection);
        recipient.Parameters.AddWithValue("id", RecipientIdOf(email));
        recipient.Parameters.AddWithValue("by", by);
        (await recipient.ExecuteNonQueryAsync(cancellationToken)).ShouldBeInRange(0, 1);
    }

    /// <summary>
    /// Puts the instant the membership's newest invitation mail was requested the span given ahead of the database's
    /// now (#294), as a hand-edited row or a database clock that moved back leaves it. The membership row only: the
    /// recipient cooldown of its address is left as it is.
    /// </summary>
    public async Task SetInvitationRequestedAheadAsync(
        Guid membership,
        TimeSpan ahead,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "UPDATE organisation.memberships SET invitation_requested_at = now() + @ahead WHERE id = @id AND invitation_requested_at IS NOT NULL",
            connection);
        command.Parameters.AddWithValue("id", membership);
        command.Parameters.AddWithValue("ahead", ahead);
        (await command.ExecuteNonQueryAsync(cancellationToken)).ShouldBe(
            1,
            $"There is no membership {membership} whose invitation mail was requested.");
    }

    /// <summary>
    /// The id of an address's invitation recipient row (#265): a name-based UUID version 8 (RFC 9562), the first 16
    /// bytes of the SHA-256 of Organisation's namespace and the address as the domain stores it (trimmed, lower-case),
    /// with the version and variant set. A copy of <c>InvitationRecipientId.For</c>, which it must match; the
    /// integration tests do not reference the module, as <c>HashOf</c> does not.
    /// </summary>
    public static Guid RecipientIdOf(string address)
    {
        var stored = Encoding.UTF8.GetBytes(address.Trim().ToLowerInvariant());
        var name = new byte[16 + stored.Length];
        RecipientNamespace.TryWriteBytes(name.AsSpan(0, 16), bigEndian: true, out _).ShouldBeTrue();
        stored.CopyTo(name, 16);
        var uuid = System.Security.Cryptography.SHA256.HashData(name).AsSpan(0, 16).ToArray();
        uuid[6] = (byte)((uuid[6] & 0x0F) | 0x80);
        uuid[8] = (byte)((uuid[8] & 0x3F) | 0x80);
        return new Guid(uuid, bigEndian: true);
    }

    /// <summary>Time travel for the recipient cooldown (#265): moves the instant the address was last mailed an invitation back by the span given.</summary>
    public async Task MoveRecipientMailBackAsync(
        string address,
        TimeSpan by,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "UPDATE organisation.invitation_recipients SET last_mailed_at = last_mailed_at - @by WHERE id = @id",
            connection);
        command.Parameters.AddWithValue("id", RecipientIdOf(address));
        command.Parameters.AddWithValue("by", by);
        (await command.ExecuteNonQueryAsync(cancellationToken)).ShouldBe(
            1,
            $"The address {address} was never mailed an invitation.");
    }

    /// <summary>
    /// Sets the instant the address was last mailed an invitation (#326) to the instant given, creating its recipient row
    /// when the address was never mailed, as a row edited by hand or a database clock that moved back would store it.
    /// </summary>
    public async Task SetRecipientLastMailedAtAsync(
        string address,
        DateTimeOffset lastMailedAt,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "INSERT INTO organisation.invitation_recipients (id, last_mailed_at) VALUES (@id, @at) ON CONFLICT (id) DO UPDATE SET last_mailed_at = EXCLUDED.last_mailed_at",
            connection);
        command.Parameters.AddWithValue("id", RecipientIdOf(address));
        command.Parameters.AddWithValue("at", lastMailedAt);
        (await command.ExecuteNonQueryAsync(cancellationToken)).ShouldBe(1);
    }

    /// <summary>
    /// Forgets that the address was ever mailed an invitation (#265), so a test that mails it again is not refused by
    /// its cooldown because another test of the class mailed it first. Nothing to forget is fine.
    /// </summary>
    public async Task ForgetRecipientMailAsync(
        string address,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "DELETE FROM organisation.invitation_recipients WHERE id = @id",
            connection);
        command.Parameters.AddWithValue("id", RecipientIdOf(address));
        (await command.ExecuteNonQueryAsync(cancellationToken)).ShouldBeLessThanOrEqualTo(1);
    }

    /// <summary>The instant the address was last mailed an invitation (#265), or null while it has no recipient row.</summary>
    public async Task<DateTimeOffset?> RecipientLastMailedAtAsync(
        string address,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "SELECT last_mailed_at FROM organisation.invitation_recipients WHERE id = @id",
            connection);
        command.Parameters.AddWithValue("id", RecipientIdOf(address));
        return await command.ExecuteScalarAsync(cancellationToken) is DateTime stored ? new DateTimeOffset(
            stored,
            TimeSpan.Zero) : null;
    }

    /// <summary>
    /// Sets the person's tally of invitation mails sent (#265) to the count given, all on the UTC day given, creating the
    /// row when the person has sent none yet. Pass the day the module counts on, the database's (<see cref="TodayUtcAsync"/>).
    /// </summary>
    public async Task SetSenderMailsAsync(
        Guid person,
        DateOnly day,
        int count,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            """
            INSERT INTO organisation.invitation_senders (person_id, mail_day, mails_that_day) VALUES (@person, @day, @count)
            ON CONFLICT (person_id) DO UPDATE SET mail_day = excluded.mail_day, mails_that_day = excluded.mails_that_day
            """,
            connection);
        command.Parameters.AddWithValue("person", person);
        command.Parameters.Add(new NpgsqlParameter("day", NpgsqlDbType.Date) { Value = day });
        command.Parameters.AddWithValue("count", count);
        (await command.ExecuteNonQueryAsync(cancellationToken)).ShouldBe(1);
    }

    /// <summary>Time travel for the sender cap (#265): moves the day of the person's tally back by one, as if their mails had been sent yesterday (UTC).</summary>
    public async Task MoveSenderMailDayBackAsync(
        Guid person,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "UPDATE organisation.invitation_senders SET mail_day = mail_day - 1 WHERE person_id = @person",
            connection);
        command.Parameters.AddWithValue("person", person);
        (await command.ExecuteNonQueryAsync(cancellationToken)).ShouldBe(
            1,
            $"The person {person} has sent no invitation mail.");
    }

    /// <summary>Deletes the person's invitation sender row (#265), if any, as if they had never requested a mail.</summary>
    public async Task ForgetSenderAsync(
        Guid person,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "DELETE FROM organisation.invitation_senders WHERE person_id = @person",
            connection);
        command.Parameters.AddWithValue("person", person);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>The person's stored tally of invitation mails sent on its counted day (#265).</summary>
    public async Task<int> SenderMailsThatDayAsync(
        Guid person,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "SELECT mails_that_day FROM organisation.invitation_senders WHERE person_id = @person",
            connection);
        command.Parameters.AddWithValue("person", person);
        return (int)(await command.ExecuteScalarAsync(cancellationToken) ?? throw new InvalidOperationException($"The person {person} has sent no invitation mail."));
    }

    /// <summary>
    /// Sets the pharmacy's tally of invitation mails to the count given, all of them requested on the UTC day given. Pass
    /// the day the module counts on, the database's (<see cref="TodayUtcAsync"/>).
    /// </summary>
    public async Task SetInvitationMailsAsync(
        Guid pharmacy,
        DateOnly day,
        int count,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "UPDATE organisation.pharmacies SET invitation_mail_day = @day, invitation_mails_that_day = @count WHERE id = @id",
            connection);
        command.Parameters.AddWithValue("id", pharmacy);
        command.Parameters.Add(new NpgsqlParameter("day", NpgsqlDbType.Date) { Value = day });
        command.Parameters.AddWithValue("count", count);
        (await command.ExecuteNonQueryAsync(cancellationToken)).ShouldBe(1, $"There is no pharmacy {pharmacy}.");
    }

    /// <summary>The database's instant as a statement reads it now, which a clock on another host need not match.</summary>
    public async Task<DateTimeOffset> NowAsync(CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand("SELECT clock_timestamp()", connection);
        return new DateTimeOffset(
            (DateTime)(await command.ExecuteScalarAsync(cancellationToken) ?? throw new InvalidOperationException("The database answered no instant.")),
            TimeSpan.Zero);
    }

    /// <summary>The database's UTC day, which the module counts invitation mails on (docs/adr/0004).</summary>
    public async Task<DateOnly> TodayUtcAsync(CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand("SELECT (now() AT TIME ZONE 'utc')::date", connection);
        return (DateOnly)(await command.ExecuteScalarAsync(cancellationToken) ?? throw new InvalidOperationException("The database answered no day."));
    }

    /// <summary>Time travel for the daily cap: moves the day of the pharmacy's tally back by one, as if its mails had been requested yesterday (UTC).</summary>
    public async Task MoveInvitationMailDayBackAsync(
        Guid pharmacy,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "UPDATE organisation.pharmacies SET invitation_mail_day = invitation_mail_day - 1 WHERE id = @id AND invitation_mail_day IS NOT NULL",
            connection);
        command.Parameters.AddWithValue("id", pharmacy);
        (await command.ExecuteNonQueryAsync(cancellationToken)).ShouldBe(
            1,
            $"There is no pharmacy {pharmacy} that has counted an invitation mail.");
    }

    /// <summary>The pharmacy's stored tally of invitation mails on its counted day.</summary>
    public async Task<int> InvitationMailsThatDayAsync(
        Guid pharmacy,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "SELECT invitation_mails_that_day FROM organisation.pharmacies WHERE id = @id",
            connection);
        command.Parameters.AddWithValue("id", pharmacy);
        return (int)(await command.ExecuteScalarAsync(cancellationToken) ?? throw new InvalidOperationException($"There is no pharmacy {pharmacy}."));
    }

    /// <summary>The UTC day the pharmacy's stored tally of invitation mails counts (#294), or null while it has counted none.</summary>
    public async Task<DateOnly?> InvitationMailDayAsync(
        Guid pharmacy,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "SELECT invitation_mail_day FROM organisation.pharmacies WHERE id = @id",
            connection);
        command.Parameters.AddWithValue("id", pharmacy);
        var day = await command.ExecuteScalarAsync(cancellationToken) ?? throw new InvalidOperationException($"There is no pharmacy {pharmacy}.");
        return day is DBNull ? null : (DateOnly)day;
    }

    /// <summary>The pharmacy row's version (<c>xmin</c>), which every update of the row moves on.</summary>
    public async Task<long> PharmacyRowVersionAsync(
        Guid pharmacy,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "SELECT xmin::text::bigint FROM organisation.pharmacies WHERE id = @id",
            connection);
        command.Parameters.AddWithValue("id", pharmacy);
        return (long)(await command.ExecuteScalarAsync(cancellationToken) ?? throw new InvalidOperationException($"There is no pharmacy {pharmacy}."));
    }

    /// <summary>The invitation version the membership's mail was recorded for, or null while none was.</summary>
    public async Task<int?> InvitationMailedForAsync(
        Guid membership,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "SELECT invitation_mailed_for FROM organisation.memberships WHERE id = @id",
            connection);
        command.Parameters.AddWithValue("id", membership);
        var mailedFor = await command.ExecuteScalarAsync(cancellationToken) ?? throw new InvalidOperationException($"There is no membership {membership}.");
        return mailedFor is DBNull ? null : (int)mailedFor;
    }

    /// <summary>The number of the pharmacy's memberships, whatever their status.</summary>
    public async Task<long> MembershipsOfAsync(
        Guid pharmacy,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM organisation.memberships WHERE pharmacy_id = @id",
            connection);
        command.Parameters.AddWithValue("id", pharmacy);
        return (long)(await command.ExecuteScalarAsync(cancellationToken) ?? 0L);
    }

    /// <summary>The token hashes of the membership's stored links, in hash order; empty when it keeps none.</summary>
    public async Task<List<string>> TokenHashesAsync(
        Guid membership,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            $"SELECT {LinkHashes} FROM organisation.memberships m WHERE m.id = @id",
            connection);
        command.Parameters.AddWithValue("id", membership);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        (await reader.ReadAsync(cancellationToken)).ShouldBeTrue($"There is no membership {membership}.");
        return [.. reader.GetFieldValue<string[]>(0)];
    }

    /// <summary>The statuses of the pharmacy's memberships of the address, oldest first.</summary>
    public async Task<List<string>> StatusesOfAsync(
        Guid pharmacy,
        string email,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "SELECT status FROM organisation.memberships WHERE pharmacy_id = @pharmacy AND email = @email ORDER BY id",
            connection);
        command.Parameters.AddWithValue("pharmacy", pharmacy);
        command.Parameters.AddWithValue("email", email);
        List<string> statuses = [];
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            statuses.Add(reader.GetString(0));
        }

        return statuses;
    }

    /// <summary>The realm user's address, as the domain stores it: trimmed and lower-case.</summary>
    public async Task<string> EmailOfAsync(string user)
    {
        using var claims = await ClaimsOfAsync(user);
        return (claims.RootElement.GetProperty("email").GetString() ?? throw new InvalidOperationException($"{user} has no email.")).Trim().ToLowerInvariant();
    }

    /// <summary>The realm user's Keycloak subject: the person a membership belongs to.</summary>
    public async Task<Guid> SubjectOfAsync(string user)
    {
        using var claims = await ClaimsOfAsync(user);
        return Guid.Parse(claims.RootElement.GetProperty("sub").GetString() ?? throw new InvalidOperationException($"{user} has no subject."));
    }

    /// <summary>The realm user's display name, as accepting an invitation stores it.</summary>
    public async Task<string> NameOfAsync(string user)
    {
        using var claims = await ClaimsOfAsync(user);
        return claims.RootElement.GetProperty("name").GetString() ?? throw new InvalidOperationException($"{user} has no name.");
    }

    /// <summary>The person's active memberships in every pharmacy, oldest first.</summary>
    public async Task<List<ActiveMembership>> ActiveMembershipsOfAsync(
        Guid person,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "SELECT id, pharmacy_id FROM organisation.memberships WHERE person_id = @person AND status = 'Active' ORDER BY id",
            connection);
        command.Parameters.AddWithValue("person", person);
        List<ActiveMembership> memberships = [];
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            memberships.Add(new ActiveMembership(reader.GetGuid(0), reader.GetGuid(1)));
        }

        return memberships;
    }

    /// <summary>The membership's status, person, name and link hashes as stored: what accepting an invitation writes.</summary>
    public async Task<StoredMember> MemberAsync(
        Guid membership,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            $"SELECT status, person_id, name, {LinkHashes} FROM organisation.memberships m WHERE m.id = @id",
            connection);
        command.Parameters.AddWithValue("id", membership);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        (await reader.ReadAsync(cancellationToken)).ShouldBeTrue($"There is no membership {membership}.");
        return new StoredMember(
            reader.GetString(0),
            await reader.IsDBNullAsync(1, cancellationToken) ? null : reader.GetGuid(1),
            await reader.IsDBNullAsync(2, cancellationToken) ? null : reader.GetString(2),
            [.. reader.GetFieldValue<string[]>(3)]);
    }

    /// <summary>The membership's address as stored; none once an erasure forgot it (#115).</summary>
    public async Task<string?> EmailOfMembershipAsync(
        Guid membership,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "SELECT email FROM organisation.memberships WHERE id = @id",
            connection);
        command.Parameters.AddWithValue("id", membership);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        (await reader.ReadAsync(cancellationToken)).ShouldBeTrue($"There is no membership {membership}.");
        return await reader.IsDBNullAsync(0, cancellationToken) ? null : reader.GetString(0);
    }

    /// <summary>The ids of every membership, in any pharmacy and status, whose stored address is <paramref name="address"/>.</summary>
    public async Task<List<Guid>> MembershipIdsWithEmailAsync(
        string address,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "SELECT id FROM organisation.memberships WHERE email = @email ORDER BY id",
            connection);
        command.Parameters.AddWithValue("email", address);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        List<Guid> ids = [];
        while (await reader.ReadAsync(cancellationToken))
        {
            ids.Add(reader.GetGuid(0));
        }

        return ids;
    }

    /// <summary>Ends the membership by hand, past the aggregate, so a test can leave a pharmacy with another manager only.</summary>
    public async Task EndMembershipByHandAsync(
        Guid membership,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "UPDATE organisation.memberships SET status = 'Ended', ended_at = now() WHERE id = @id AND status = 'Active'",
            connection);
        command.Parameters.AddWithValue("id", membership);
        (await command.ExecuteNonQueryAsync(cancellationToken)).ShouldBe(1, $"membership {membership} was not active");
    }

    /// <summary>The membership's status, role, job function and end as stored.</summary>
    public async Task<StoredMembership> MembershipAsync(
        Guid membership,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "SELECT status, role, job_function, ended_at FROM organisation.memberships WHERE id = @id",
            connection);
        command.Parameters.AddWithValue("id", membership);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        (await reader.ReadAsync(cancellationToken)).ShouldBeTrue($"There is no membership {membership}.");
        return new StoredMembership(
            reader.GetString(0),
            reader.GetString(1),
            reader.GetString(2),
            await reader.IsDBNullAsync(3, cancellationToken) ? null : reader.GetFieldValue<DateTimeOffset>(3));
    }

    /// <summary>The number of the pharmacy's memberships that are active and hold the role Manager.</summary>
    public async Task<long> ActiveManagersAsync(
        Guid pharmacy,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM organisation.memberships WHERE pharmacy_id = @pharmacy AND status = 'Active' AND role = 'Manager'",
            connection);
        command.Parameters.AddWithValue("pharmacy", pharmacy);
        return (long)(await command.ExecuteScalarAsync(cancellationToken) ?? 0L);
    }

    /// <summary>The number of pharmacies stored under the name.</summary>
    public async Task<long> PharmaciesNamedAsync(
        string name,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM organisation.pharmacies WHERE name = @name",
            connection);
        command.Parameters.AddWithValue("name", name);
        return (long)(await command.ExecuteScalarAsync(cancellationToken) ?? 0L);
    }

    /// <summary>The pharmacy row's PostgreSQL row version (<c>xmin</c>), which every update of the row moves on.</summary>
    public async Task<string> RowVersionAsync(
        Guid pharmacy,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "SELECT xmin::text FROM organisation.pharmacies WHERE id = @id",
            connection);
        command.Parameters.AddWithValue("id", pharmacy);
        return (string)(await command.ExecuteScalarAsync(cancellationToken) ?? throw new InvalidOperationException($"There is no pharmacy {pharmacy}."));
    }

    /// <summary>
    /// Opens a transaction that holds the pharmacy's row and its memberships' rows, so every request that writes them
    /// waits after it has loaded the pharmacy until the transaction ends. <c>FOR UPDATE</c> locks the rows without
    /// moving their row version, so what the requests loaded stays current. Disposing the lock closes its connection.
    /// </summary>
    public async Task<PharmacyLock> LockPharmacyAsync(
        Guid pharmacy,
        CancellationToken cancellationToken)
    {
        var connection = await OpenAsync(cancellationToken);
        try
        {
            var transaction = await connection.BeginTransactionAsync(cancellationToken);
            await using (var row = new NpgsqlCommand(
                "SELECT 1 FROM organisation.pharmacies WHERE id = @id FOR UPDATE",
                connection,
                transaction))
            {
                row.Parameters.AddWithValue("id", pharmacy);
                (await row.ExecuteScalarAsync(cancellationToken)).ShouldNotBeNull();
            }

            await using (var memberships = new NpgsqlCommand(
                "SELECT 1 FROM organisation.memberships WHERE pharmacy_id = @id FOR UPDATE",
                connection,
                transaction))
            {
                memberships.Parameters.AddWithValue("id", pharmacy);
                await memberships.ExecuteNonQueryAsync(cancellationToken);
            }

            return new PharmacyLock(connection, transaction);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    /// <summary>
    /// Opens a transaction that holds the invitation recipients' table (#265) in SHARE mode, so every request that inserts
    /// or updates a recipient waits, as it commits, until the transaction ends. Disposing the lock closes its connection.
    /// </summary>
    public async Task<PharmacyLock> LockInvitationRecipientsAsync(CancellationToken cancellationToken)
    {
        var connection = await OpenAsync(cancellationToken);
        try
        {
            var transaction = await connection.BeginTransactionAsync(cancellationToken);
            await using (var table = new NpgsqlCommand(
                "LOCK TABLE organisation.invitation_recipients IN SHARE MODE",
                connection,
                transaction))
            {
                await table.ExecuteNonQueryAsync(cancellationToken);
            }

            return new PharmacyLock(connection, transaction);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    /// <summary>
    /// Opens a transaction that inserts the address's recipient row (#375) and holds it uncommitted, so a request that
    /// inserts or locks that recipient waits for it until the transaction ends; a request for any other address does
    /// not. Disposing the lock rolls the row back and closes its connection.
    /// </summary>
    public async Task<PharmacyLock> HoldNewInvitationRecipientAsync(
        string address,
        CancellationToken cancellationToken)
    {
        var connection = await OpenAsync(cancellationToken);
        try
        {
            var transaction = await connection.BeginTransactionAsync(cancellationToken);
            await using (var row = new NpgsqlCommand(
                "INSERT INTO organisation.invitation_recipients (id, last_mailed_at) VALUES (@id, '-infinity')",
                connection,
                transaction))
            {
                row.Parameters.AddWithValue("id", RecipientIdOf(address));
                (await row.ExecuteNonQueryAsync(cancellationToken)).ShouldBe(
                    1,
                    $"The address {address} has a recipient row already.");
            }

            return new PharmacyLock(connection, transaction);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    /// <summary>
    /// Opens a transaction that holds the address's erasure lock (#513), the transaction-scoped advisory lock an erasure
    /// request and an invitation of the address take, so a request that holds that address waits for it until the
    /// transaction ends; a request for any other address does not. The key names the address by its recipient id, never
    /// in clear, and must match <c>ErasureLocks.AddressKey</c>. Disposing the lock releases it and closes its connection.
    /// </summary>
    public async Task<PharmacyLock> HoldErasureAddressAsync(
        string address,
        CancellationToken cancellationToken)
    {
        var connection = await OpenAsync(cancellationToken);
        try
        {
            var transaction = await connection.BeginTransactionAsync(cancellationToken);
            await using (var hold = new NpgsqlCommand(
                "SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))",
                connection,
                transaction))
            {
                hold.Parameters.AddWithValue("key", ErasureAddressKey(address));
                await hold.ExecuteNonQueryAsync(cancellationToken);
            }

            return new PharmacyLock(connection, transaction);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    /// <summary>
    /// Opens a transaction that holds the person's erasure lock (#513), the transaction-scoped advisory lock an erasure
    /// request, an acceptance and a registration of the person take, so each waits for it until the transaction ends. The
    /// key must match <c>ErasureLocks.PersonKey</c>. Disposing the lock releases it and closes its connection.
    /// </summary>
    public async Task<PharmacyLock> HoldErasurePersonAsync(
        Guid person,
        CancellationToken cancellationToken)
    {
        var connection = await OpenAsync(cancellationToken);
        try
        {
            var transaction = await connection.BeginTransactionAsync(cancellationToken);
            await using (var hold = new NpgsqlCommand(
                "SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))",
                connection,
                transaction))
            {
                hold.Parameters.AddWithValue("key", $"organisation.erasure-person:{person:D}");
                await hold.ExecuteNonQueryAsync(cancellationToken);
            }

            return new PharmacyLock(connection, transaction);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    /// <summary>
    /// Opens a transaction that holds the person's invitation sender row (#375) with <c>FOR UPDATE</c>, so a request
    /// that locks that sender waits for it until the transaction ends; a request of any other sender does not. The person
    /// must have a row already. Disposing the lock closes its connection.
    /// </summary>
    public async Task<PharmacyLock> HoldInvitationSenderAsync(
        Guid person,
        CancellationToken cancellationToken)
    {
        var connection = await OpenAsync(cancellationToken);
        try
        {
            var transaction = await connection.BeginTransactionAsync(cancellationToken);
            await using (var row = new NpgsqlCommand(
                "SELECT 1 FROM organisation.invitation_senders WHERE person_id = @person FOR UPDATE",
                connection,
                transaction))
            {
                row.Parameters.AddWithValue("person", person);
                (await row.ExecuteScalarAsync(cancellationToken)).ShouldNotBeNull($"The person {person} has sent no invitation mail.");
            }

            return new PharmacyLock(connection, transaction);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    /// <summary>
    /// Opens a transaction that holds the invitation senders' table (#369) in ACCESS EXCLUSIVE mode, so every request that
    /// reads, inserts or locks a sender waits at its first statement on the table until the transaction ends. Disposing
    /// the lock closes its connection.
    /// </summary>
    public async Task<PharmacyLock> LockInvitationSendersAsync(CancellationToken cancellationToken)
    {
        var connection = await OpenAsync(cancellationToken);
        try
        {
            var transaction = await connection.BeginTransactionAsync(cancellationToken);
            await using (var table = new NpgsqlCommand(
                "LOCK TABLE organisation.invitation_senders IN ACCESS EXCLUSIVE MODE",
                connection,
                transaction))
            {
                await table.ExecuteNonQueryAsync(cancellationToken);
            }

            return new PharmacyLock(connection, transaction);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    /// <summary>
    /// Polls the organisation database until the given number of backends wait for the gate's rows or keys, directly or
    /// behind each other through rows and keys, and fails the test when they do not within 30 seconds. Other tests run
    /// against the same database at the same time, so a backend counts only when it waits for a row, transaction or
    /// advisory key the gate holds, or for one a backend already counted holds (#561): a second request that waits for a
    /// row behind the first is blocked by the first, not by the gate. A backend queued on a table, the gate's or a counted
    /// request's, is never counted, whoever sent it.
    /// </summary>
    public Task WaitUntilBlockedAsync(
        PharmacyLock gate,
        int expected,
        CancellationToken cancellationToken) =>
        WaitUntilBlockedAsync(gate, expected, TimeSpan.FromSeconds(30), cancellationToken);

    /// <summary>As above, failing the test when they do not within <paramref name="within"/>.</summary>
    public async Task WaitUntilBlockedAsync(
        PharmacyLock gate,
        int expected,
        TimeSpan within,
        CancellationToken cancellationToken) =>
        (await TryWaitUntilBlockedAsync(gate, expected, within, cancellationToken)).ShouldBeTrue(NeverWaited);

    /// <summary>
    /// As above, answering whether the given number of backends wait for the gate within <paramref name="within"/>
    /// instead of failing the test when they do not.
    /// </summary>
    public Task<bool> TryWaitUntilBlockedAsync(
        PharmacyLock gate,
        int expected,
        TimeSpan within,
        CancellationToken cancellationToken) =>
        TryWaitUntilAsync(BehindRowsAndKeys(gate), expected, within, cancellationToken);

    /// <summary>Polls until at least one backend waits for the gate's rows or keys, and fails the test when none does within 30 seconds.</summary>
    public async Task WaitUntilAnyBlockedAsync(
        PharmacyLock gate,
        CancellationToken cancellationToken) =>
        (await BlockedWithinAsync(
            BehindRowsAndKeys(gate),
            1,
            TimeSpan.FromSeconds(30),
            cancellationToken)).ShouldBeGreaterThanOrEqualTo(1L, "no request ever waited for the gate");

    /// <summary>
    /// For a gate that locks a whole table (<see cref="LockInvitationSendersAsync"/>, <see cref="LockInvitationRecipientsAsync"/>):
    /// polls until the given number of backends of the test's <paramref name="addresses"/> wait for the gate, and fails
    /// the test when they do not within 30 seconds (#561). A backend counts when the gate blocks it and it holds the
    /// erasure key of one of the addresses, which every invite and renewal takes before the recipient and sender rows
    /// (ADR 0036), or when it waits behind one so counted through rows and keys. An invitation of another address,
    /// another test's, waits at the same gate but holds no key of these, so it is not counted.
    /// </summary>
    public Task WaitUntilBlockedAsync(
        PharmacyLock gate,
        IReadOnlyCollection<string> addresses,
        int expected,
        CancellationToken cancellationToken) =>
        WaitUntilBlockedAsync(gate, addresses, expected, TimeSpan.FromSeconds(30), cancellationToken);

    /// <summary>As above, failing the test when they do not within <paramref name="within"/>.</summary>
    public async Task WaitUntilBlockedAsync(
        PharmacyLock gate,
        IReadOnlyCollection<string> addresses,
        int expected,
        TimeSpan within,
        CancellationToken cancellationToken) =>
        (await TryWaitUntilBlockedAsync(
            gate,
            addresses,
            expected,
            within,
            cancellationToken)).ShouldBeTrue(NeverWaited);

    /// <summary>As above, answering whether they wait within <paramref name="within"/> instead of failing the test.</summary>
    public Task<bool> TryWaitUntilBlockedAsync(
        PharmacyLock gate,
        IReadOnlyCollection<string> addresses,
        int expected,
        TimeSpan within,
        CancellationToken cancellationToken) =>
        TryWaitUntilAsync(BehindAddresses(gate, addresses), expected, within, cancellationToken);

    /// <summary>Polls until at least one backend of the test's <paramref name="addresses"/> waits for the gate, and fails the test when none does within 30 seconds.</summary>
    public async Task WaitUntilAnyBlockedAsync(
        PharmacyLock gate,
        IReadOnlyCollection<string> addresses,
        CancellationToken cancellationToken) =>
        (await BlockedWithinAsync(
            BehindAddresses(gate, addresses),
            1,
            TimeSpan.FromSeconds(30),
            cancellationToken)).ShouldBeGreaterThanOrEqualTo(1L, "no request ever waited for the gate");

    /// <summary>
    /// The backends that wait directly for a row, transaction or key the gate's backend holds and hold a lock on the
    /// service's durable inbox (<c>wolverine.wolverine_incoming_envelopes</c>): requests that stored an envelope there in
    /// their open transaction before they came to wait for the gate's rows. A backend queued on a table the gate holds
    /// is not counted, whatever else it holds (#561).
    /// </summary>
    public async Task<long> WaitersHoldingIncomingEnvelopesAsync(
        PharmacyLock gate,
        CancellationToken cancellationToken)
    {
        Ensure.That(gate).IsNotNull();
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(GateWaiters.DirectWaitersHoldingIncomingEnvelopes, connection);
        command.Parameters.AddWithValue("gate", gate.ProcessId);
        return (long)(await command.ExecuteScalarAsync(cancellationToken) ?? 0L);
    }

    /// <summary>
    /// The mail requests of the pharmacy the service holds, handled or not: the envelopes of InvitationMailRequestedV1 in
    /// its durable inbox and its dead letters whose body names the pharmacy's id.
    /// </summary>
    public async Task<long> MailRequestsOfPharmacyAsync(
        Guid pharmacy,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            """
            SELECT (SELECT count(*) FROM wolverine.wolverine_incoming_envelopes
                    WHERE message_type = @type AND position(convert_to(@pharmacy, 'UTF8') in body) > 0)
                 + (SELECT count(*) FROM wolverine.wolverine_dead_letters
                    WHERE message_type = @type AND position(convert_to(@pharmacy, 'UTF8') in body) > 0)
            """,
            connection);
        command.Parameters.AddWithValue("type", MailRequestType);
        command.Parameters.AddWithValue("pharmacy", pharmacy.ToString());
        return (long)(await command.ExecuteScalarAsync(cancellationToken) ?? 0L);
    }

    /// <summary>The deadlocks PostgreSQL has detected in the organisation database since its statistics were reset.</summary>
    public async Task<long> DeadlocksAsync(CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "SELECT deadlocks FROM pg_stat_database WHERE datname = current_database()",
            connection);
        return (long)(await command.ExecuteScalarAsync(cancellationToken) ?? 0L);
    }

    /// <summary>
    /// The organisation database's deadlock count once it has settled: the same over two seconds. A backend reports a
    /// deadlock when it next goes idle, so read it settled before a deadlock that is to be counted.
    /// </summary>
    public async Task<long> SettledDeadlocksAsync(CancellationToken cancellationToken)
    {
        var started = TimeProvider.System.GetTimestamp();
        var deadlocks = await DeadlocksAsync(cancellationToken);
        var stableSince = TimeProvider.System.GetTimestamp();
        while (TimeProvider.System.GetElapsedTime(stableSince) < TimeSpan.FromSeconds(2))
        {
            TimeProvider.System.GetElapsedTime(started).ShouldBeLessThan(
                TimeSpan.FromSeconds(30),
                "the organisation database's deadlock count never settled");
            await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken);
            var now = await DeadlocksAsync(cancellationToken);
            if (now != deadlocks)
            {
                deadlocks = now;
                stableSince = TimeProvider.System.GetTimestamp();
            }
        }

        return deadlocks;
    }

    /// <summary>
    /// Polls the organisation database's deadlock count until it rose above the given one, and fails the test when it
    /// does not within 30 seconds. A backend reports its statistics when it goes idle, up to about ten seconds late.
    /// </summary>
    public async Task ShouldHaveDeadlockedSinceAsync(
        long before,
        CancellationToken cancellationToken)
    {
        var started = TimeProvider.System.GetTimestamp();
        var deadlocks = await DeadlocksAsync(cancellationToken);
        while (deadlocks <= before && TimeProvider.System.GetElapsedTime(started) < TimeSpan.FromSeconds(30))
        {
            await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken);
            deadlocks = await DeadlocksAsync(cancellationToken);
        }

        deadlocks.ShouldBeGreaterThan(
            before,
            "the request never ended in a deadlock, so the test never exercised the path it guards");
    }

    /// <summary>
    /// Polls the service's durable inbox (<c>wolverine.wolverine_incoming_envelopes</c>) until it holds the mail request
    /// of the membership, found by its message type and the membership's id in its body, and answers the envelope; fails
    /// the test when there is none within 30 seconds. Wolverine keeps a handled envelope for a while, so it is found also
    /// once the mail is out.
    /// </summary>
    public Task<MailRequestEnvelope> MailRequestEnvelopeAsync(
        Guid membership,
        CancellationToken cancellationToken) =>
        MailRequestEnvelopeAsync(membership, minimumAttempts: 0, TimeSpan.FromSeconds(30), cancellationToken);

    /// <summary>As above, once the envelope has been tried at least <paramref name="minimumAttempts"/> times.</summary>
    public async Task<MailRequestEnvelope> MailRequestEnvelopeAsync(
        Guid membership,
        int minimumAttempts,
        TimeSpan within,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        var started = TimeProvider.System.GetTimestamp();
        while (true)
        {
            await using var command = new NpgsqlCommand(
                """
                SELECT id, received_at, attempts, body FROM wolverine.wolverine_incoming_envelopes
                WHERE message_type = @type AND position(convert_to(@membership, 'UTF8') in body) > 0
                """,
                connection);
            command.Parameters.AddWithValue("type", MailRequestType);
            command.Parameters.AddWithValue("membership", membership.ToString());
            await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
            {
                if (await reader.ReadAsync(cancellationToken))
                {
                    var envelope = new MailRequestEnvelope(
                        reader.GetGuid(0),
                        reader.GetString(1),
                        reader.GetInt32(2),
                        MessageJson(reader.GetFieldValue<byte[]>(3)));
                    if (envelope.Attempts >= minimumAttempts) return envelope;
                }
            }

            if (TimeProvider.System.GetElapsedTime(started) >= within)
            {
                throw new TimeoutException($"no envelope of InvitationMailRequestedV1 for {membership} with at least {minimumAttempts} attempt(s) within {within.TotalSeconds:0} s");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken);
        }
    }

    /// <summary>
    /// Polls the stored envelope that <see cref="RedeliverAsync"/> handed back until Wolverine has taken it again: a node
    /// owns it, it was tried, its status moved on, or it left the inbox (dead-lettered or handled and dropped). Fails the
    /// test when it is still waiting after <paramref name="within"/>.
    /// </summary>
    public async Task WaitUntilTakenAsync(
        Guid envelope,
        TimeSpan within,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        var started = TimeProvider.System.GetTimestamp();
        while (true)
        {
            await using var command = new NpgsqlCommand(
                "SELECT count(*) FROM wolverine.wolverine_incoming_envelopes WHERE id = @id AND status = 'Incoming' AND owner_id = 0 AND attempts = 0",
                connection);
            command.Parameters.AddWithValue("id", envelope);
            if ((long)(await command.ExecuteScalarAsync(cancellationToken) ?? 0L) == 0) return;

            if (TimeProvider.System.GetElapsedTime(started) >= within)
            {
                throw new TimeoutException($"Wolverine had not taken the handed-back envelope {envelope} again after {within.TotalSeconds:0} s");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken);
        }
    }

    /// <summary>
    /// Polls the service's dead letters (<c>wolverine.wolverine_dead_letters</c>) until it holds the mail request of the
    /// membership, and answers the row: its id, its exception message, its message's JSON and the whole row as JSON text
    /// with the body escaped. Fails the test when there is none within <paramref name="within"/>.
    /// </summary>
    public async Task<MailRequestDeadLetter> MailRequestDeadLetterAsync(
        Guid membership,
        TimeSpan within,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        var started = TimeProvider.System.GetTimestamp();
        while (true)
        {
            await using var command = new NpgsqlCommand(
                """
                SELECT id, exception_message, body,
                       (to_jsonb(dead_letter) - 'body' || jsonb_build_object('body', encode(dead_letter.body, 'escape')))::text,
                       coalesce(exception_type, '')
                FROM wolverine.wolverine_dead_letters dead_letter
                WHERE message_type = @type AND position(convert_to(@membership, 'UTF8') in body) > 0
                """,
                connection);
            command.Parameters.AddWithValue("type", MailRequestType);
            command.Parameters.AddWithValue("membership", membership.ToString());
            await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
            {
                if (await reader.ReadAsync(cancellationToken))
                {
                    var body = reader.GetFieldValue<byte[]>(2);
                    return new MailRequestDeadLetter(
                        reader.GetGuid(0),
                        await reader.IsDBNullAsync(1, cancellationToken) ? string.Empty : reader.GetString(1),
                        MessageJson(body),
                        reader.GetString(3),
                        reader.GetString(4),
                        AttemptsIn(body));
                }
            }

            if (TimeProvider.System.GetElapsedTime(started) >= within)
            {
                throw new TimeoutException($"Organisation had not dead-lettered the mail request of {membership} after {within.TotalSeconds:0} s");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken);
        }
    }

    /// <summary>
    /// The exception message of the membership's dead-lettered mail request, or null while
    /// <c>wolverine.wolverine_dead_letters</c> holds none for it; asks once, without waiting.
    /// </summary>
    public async Task<string?> MailRequestDeadLetterReasonAsync(
        Guid membership,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            """
            SELECT coalesce(exception_message, '') FROM wolverine.wolverine_dead_letters
            WHERE message_type = @type AND position(convert_to(@membership, 'UTF8') in body) > 0
            LIMIT 1
            """,
            connection);
        command.Parameters.AddWithValue("type", MailRequestType);
        command.Parameters.AddWithValue("membership", membership.ToString());
        return (string?)await command.ExecuteScalarAsync(cancellationToken);
    }

    /// <summary>
    /// Hands a stored envelope of the durable inbox back to Wolverine as one no node has taken yet (<c>Incoming</c>,
    /// owner 0, no attempts), as a node that died while handling it leaves it; the durability agent recovers it and
    /// delivers it again. Used on a handled mail request, it delivers that request a second time.
    /// </summary>
    public async Task RedeliverAsync(
        Guid envelope,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "UPDATE wolverine.wolverine_incoming_envelopes SET status = 'Incoming', owner_id = 0, attempts = 0, keep_until = NULL WHERE id = @id",
            connection);
        command.Parameters.AddWithValue("id", envelope);
        (await command.ExecuteNonQueryAsync(cancellationToken)).ShouldBe(1, $"There is no stored envelope {envelope}.");
    }

    /// <summary>
    /// Writes a pending erasure of the person by hand (#514), as the request logs it, but without its confirmation mail
    /// request: nothing handles it, so it stays pending for as long as the test needs.
    /// </summary>
    public async Task<Guid> InsertPendingErasureAsync(
        Guid person,
        Guid requestedBy,
        CancellationToken cancellationToken)
    {
        var erasure = Guid.CreateVersion7();
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            """
            INSERT INTO organisation.erasures (id, requested_by, requested_at, confirmation, confirmation_handled_at, person_id)
            VALUES (@id, @requestedBy, now(), 'Pending', NULL, @person)
            """,
            connection);
        command.Parameters.AddWithValue("id", erasure);
        command.Parameters.AddWithValue("requestedBy", requestedBy);
        command.Parameters.AddWithValue("person", person);
        (await command.ExecuteNonQueryAsync(cancellationToken)).ShouldBe(1);
        return erasure;
    }

    /// <summary>How many erasures in the log hold the person, that is, are pending for them (#514).</summary>
    public async Task<long> PendingErasuresOfAsync(
        Guid person,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM organisation.erasures WHERE person_id = @person",
            connection);
        command.Parameters.AddWithValue("person", person);
        return (long)(await command.ExecuteScalarAsync(cancellationToken) ?? 0L);
    }

    /// <summary>
    /// Polls the service's dead letters until it holds the confirmation mail request of the erasure (#512), matched by
    /// its body holding the erasure's id, and answers the dead letter's id. Fails the test when there is none within
    /// <paramref name="within"/>.
    /// </summary>
    public async Task<Guid> ErasureConfirmationDeadLetterAsync(
        Guid erasure,
        TimeSpan within,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        var started = TimeProvider.System.GetTimestamp();
        while (true)
        {
            await using var command = new NpgsqlCommand(
                """
                SELECT id FROM wolverine.wolverine_dead_letters
                WHERE message_type = @type AND position(convert_to(@erasure, 'UTF8') in body) > 0
                LIMIT 1
                """,
                connection);
            command.Parameters.AddWithValue("type", ErasureConfirmationType);
            command.Parameters.AddWithValue("erasure", erasure.ToString("D"));
            if (await command.ExecuteScalarAsync(cancellationToken) is Guid deadLetter) return deadLetter;

            if (TimeProvider.System.GetElapsedTime(started) >= within)
            {
                throw new TimeoutException($"Organisation had not dead-lettered the confirmation mail request of erasure {erasure} after {within.TotalSeconds:0} s");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken);
        }
    }

    /// <summary>
    /// The dead letters of the service whose body holds the id in its D form, as Wolverine's JSON writes a Guid, each as
    /// <c>&lt;message type&gt; (replayable: &lt;bool&gt;)</c>; asks once, without waiting.
    /// </summary>
    public async Task<List<string>> DeadLettersHoldingAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            """
            SELECT message_type || ' (replayable: ' || replayable::text || ')' FROM wolverine.wolverine_dead_letters
            WHERE position(convert_to(@id, 'UTF8') in body) > 0
            """,
            connection);
        command.Parameters.AddWithValue("id", id.ToString("D"));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        List<string> rows = [];
        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add(reader.GetString(0));
        }

        return rows;
    }

    /// <summary>Marks the dead letter replayable, so Wolverine delivers it again.</summary>
    public async Task ReplayAsync(
        Guid deadLetter,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "UPDATE wolverine.wolverine_dead_letters SET replayable = true WHERE id = @id",
            connection);
        command.Parameters.AddWithValue("id", deadLetter);
        (await command.ExecuteNonQueryAsync(cancellationToken)).ShouldBe(1);
    }

    /// <summary>
    /// The message's JSON inside a stored envelope. Wolverine stores the whole envelope in <c>body</c>
    /// (<c>EnvelopeSerializer</c>: length-prefixed headers, then the message's bytes), so it is no UTF-8 text as a whole.
    /// </summary>
    /// <summary>
    /// The JSON message inside Wolverine's binary envelope: the first "{" from which the bytes up to the last "}" parse as
    /// one JSON object. The headers before it are binary, and a byte of a Guid or timestamp may be "{" too, so the first
    /// "{" alone is not the message's start.
    /// </summary>
    private static string MessageJson(byte[] envelope)
    {
        var end = Array.LastIndexOf(envelope, (byte)'}');
        for (var start = Array.IndexOf(envelope, (byte)'{'); start >= 0 && start < end; start = Array.IndexOf(
            envelope,
            (byte)'{',
            start + 1))
        {
            var candidate = envelope.AsMemory(start, end - start + 1);
            try
            {
                using var parsed = JsonDocument.Parse(candidate);
                if (parsed.RootElement.ValueKind == JsonValueKind.Object)
                {
                    return Encoding.UTF8.GetString(candidate.Span);
                }
            }
            catch (JsonException)
            {
                // A "{" inside the binary headers; the message starts later.
            }
        }

        throw new ShouldAssertException("the stored envelope holds no JSON message");
    }

    /// <summary>
    /// The envelope's <c>attempts</c> header: how often it had been tried when it was stored. <c>EnvelopeSerializer</c>
    /// writes each header as two length-prefixed strings, key then value, and leaves the header out while it is 0.
    /// </summary>
    private static int AttemptsIn(byte[] envelope)
    {
        // The key's length, 8, then the key.
        byte[] key = [8, .. "attempts"u8];
        var at = envelope.AsSpan().IndexOf(key);
        if (at < 0) return 0;

        var length = envelope[at + key.Length];
        var value = Encoding.UTF8.GetString(envelope, at + key.Length + 1, length);
        int.TryParse(
            value,
            System.Globalization.CultureInfo.InvariantCulture,
            out var attempts).ShouldBeTrue($"the envelope's attempts header is no number: {value}");
        return attempts;
    }

    private async Task<JsonDocument> ClaimsOfAsync(string user)
    {
        var token = await aspire.RequestAccessTokenAsync(user);
        var payload = Base64Url.DecodeFromChars(token.Split('.')[1]);
        return JsonDocument.Parse(Encoding.UTF8.GetString(payload));
    }

    /// <summary>
    /// The name of the address's erasure lock (#513, ADR 0036), the key an erasure request and an invitation of the
    /// address hold as <c>hashtextextended(name, 0)</c>: the address by its recipient id, never in clear. It must match
    /// <c>ErasureLocks.AddressKey</c>.
    /// </summary>
    private static string ErasureAddressKey(string address) => $"organisation.erasure-address:{RecipientIdOf(address):D}";

    /// <summary>The count of the backends behind the gate's rows and keys (<see cref="GateWaiters.BehindRowsAndKeys"/>).</summary>
    private static (string Sql, NpgsqlParameter[] Parameters) BehindRowsAndKeys(PharmacyLock gate)
    {
        Ensure.That(gate).IsNotNull();
        return (GateWaiters.BehindRowsAndKeys, [new NpgsqlParameter("gate", gate.ProcessId)]);
    }

    /// <summary>The count of the backends of the addresses behind a table gate (<see cref="GateWaiters.BehindAddresses"/>).</summary>
    private static (string Sql, NpgsqlParameter[] Parameters) BehindAddresses(
        PharmacyLock gate,
        IReadOnlyCollection<string> addresses)
    {
        Ensure.That(gate).IsNotNull();
        Ensure.That(addresses).IsNotNull();
        return (
            GateWaiters.BehindAddresses,
            [
                new NpgsqlParameter("gate", gate.ProcessId),
                new NpgsqlParameter(
                    "keys",
                    NpgsqlDbType.Array | NpgsqlDbType.Text) { Value = addresses.Select(ErasureAddressKey).ToArray() },
            ]);
    }

    /// <summary>
    /// Answers whether the query counts <paramref name="expected"/> backends within <paramref name="within"/>, and fails
    /// the test when it counts more.
    /// </summary>
    private async Task<bool> TryWaitUntilAsync(
        (string Sql, NpgsqlParameter[] Parameters) behind,
        int expected,
        TimeSpan within,
        CancellationToken cancellationToken)
    {
        var blocked = await BlockedWithinAsync(behind, expected, within, cancellationToken);
        if (blocked < expected) return false;

        blocked.ShouldBe(expected);
        return true;
    }

    /// <summary>
    /// The number of backends the query counts, polled until it reaches <paramref name="atLeast"/> or
    /// <paramref name="within"/> has passed, whichever comes first.
    /// </summary>
    private async Task<long> BlockedWithinAsync(
        (string Sql, NpgsqlParameter[] Parameters) behind,
        int atLeast,
        TimeSpan within,
        CancellationToken cancellationToken)
    {
        var deadline = TimeProvider.System.GetUtcNow() + within;
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(behind.Sql, connection);
        command.Parameters.AddRange(behind.Parameters);

        while (true)
        {
            var blocked = (long)(await command.ExecuteScalarAsync(cancellationToken) ?? 0L);
            if (blocked >= atLeast || TimeProvider.System.GetUtcNow() >= deadline) return blocked;

            await Task.Delay(TimeSpan.FromMilliseconds(50), cancellationToken);
        }
    }

    private async Task<NpgsqlConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var connectionString = await aspire.App.GetConnectionStringAsync("organisation-database", cancellationToken)
            ?? throw new InvalidOperationException("The organisation database has no connection string.");
        var connection = new NpgsqlConnection(connectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    /// <summary>An envelope of the service's durable inbox as the tests read it: its message's JSON.</summary>
    internal sealed record MailRequestEnvelope(
        Guid Id,
        string ReceivedAt,
        int Attempts,
        string Body);

    /// <summary>
    /// A dead letter as the tests read it: its message's JSON, the whole row as JSON text with the body escaped, its
    /// exception's type and the attempts its envelope had been tried when it was dead-lettered.
    /// </summary>
    internal sealed record MailRequestDeadLetter(
        Guid Id,
        string ExceptionMessage,
        string Body,
        string Row,
        string ExceptionType,
        int Attempts);

    /// <summary>An active membership as the tests read it back: its id and its pharmacy.</summary>
    internal sealed record ActiveMembership(
        Guid Id,
        Guid PharmacyId);

    /// <summary>A membership row as the tests read it back after accepting.</summary>
    internal sealed record StoredMember(
        string Status,
        Guid? Person,
        string? Name,
        IReadOnlyList<string> TokenHashes);

    /// <summary>A membership row as the tests read it back.</summary>
    internal sealed record StoredMembership(
        string Status,
        string Role,
        string JobFunction,
        DateTimeOffset? EndedAt);
}

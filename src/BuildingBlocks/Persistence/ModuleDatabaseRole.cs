using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Persistence;

/// <summary>
/// The database role a module's service logs in as once published, never as the server's administrator (OQ8 c on #114,
/// docs/adr/0005). The MigrationRunner ensures it after the migrations, logged in as the administrator: the role named by
/// the <c>application</c> connection string's user, with its password, may log in and nothing more, may connect to its
/// own database alone and use temporary tables there, and may read and write what the administrator made there (every
/// schema the administrator owns, later tables too, Wolverine's message storage included, which the MigrationRunner builds
/// as the administrator: <see cref="ModuleMessageStorage"/>). It holds no CREATE on the database or on any schema there,
/// so it owns nothing: no schema, no table, nothing it could attach code to that runs as whoever touches it. A CREATE on a
/// schema someone granted it by hand, <c>public</c> included, is taken back on every run, and the run fails if the role
/// still holds one, or owns anything in the database (but large objects, its own default privileges and its temporary
/// objects, which reach no other session), naming what and the role. It never changes the module's schema.
/// Every run is idempotent and re-applies everything, so a new password or a new table is picked up by the next one, a
/// CREATE an earlier run granted is taken back, and whatever keeps the role from logging in or working (an expiry, a
/// connection limit, a setting of its own) is lifted; runs on one database wait for each other, however long that takes. It may never change EF Core's migration
/// history. The session resolves names in pg_catalog alone (<see cref="AdministratorSession"/>), the role's password
/// reaches the server only as a SCRAM-SHA-256 verifier (<see cref="ScramSha256Verifier"/>), and a database grant that
/// grants nothing fails the run. It also revokes CONNECT on the server's maintenance database from PUBLIC, where a revoke
/// that changed nothing is a warning alone (<see cref="MaintenanceDatabase"/>).
/// </summary>
public static class ModuleDatabaseRole
{
    // Transaction-local settings the statement below reads: the role's name and its password's verifier reach the server as
    // bind parameters and are quoted there (format %I and %L), never spliced into SQL here, and never logged as statement text.
    private const string RoleSetting = "pharma_training.module_role";

    private const string VerifierSetting = "pharma_training.module_role_verifier";

    // EF Core's, as PersistenceRegistration names it in every module's schema.
    private const string MigrationsHistory = "__EFMigrationsHistory";

    // Every function and catalog the statement names is schema-qualified, besides the session's pinned search_path
    // (AdministratorSession): defence in depth, should the role ever hold CREATE on the database and shadow them
    // (CVE-2018-1058).
    private const string EnsureRole =
        $$"""
        DO $ensure$
        DECLARE
            role_name text := pg_catalog.current_setting('{{RoleSetting}}');
            role_verifier text := pg_catalog.current_setting('{{VerifierSetting}}');
            database_name text := pg_catalog.current_database();
            schema_name name;
            owned_objects text;
            creatable_schemas text;
            failure_state text;
            failure_message text;
            failure_detail text;
            failure_hint text;
        BEGIN
            -- The statement holds the verifier, never the password; a failure is raised again without the statement as its
            -- context, so the verifier does not reach the client's exception or a log either.
            BEGIN
                IF EXISTS (SELECT FROM pg_catalog.pg_roles WHERE rolname = role_name) THEN
                    -- Only a superuser may change SUPERUSER, REPLICATION or BYPASSRLS, which a role this created never has.
                    -- Whatever an operator, or the role itself, set since the last run to keep it from logging in or working
                    -- (an expiry, a connection limit, a setting of its own, everywhere or in its database) is lifted.
                    EXECUTE pg_catalog.format('ALTER ROLE %I WITH LOGIN NOCREATEDB NOCREATEROLE INHERIT CONNECTION LIMIT -1 VALID UNTIL %L PASSWORD %L', role_name, 'infinity', role_verifier);
                    EXECUTE pg_catalog.format('ALTER ROLE %I RESET ALL', role_name);
                    EXECUTE pg_catalog.format('ALTER ROLE %I IN DATABASE %I RESET ALL', role_name, database_name);
                ELSE
                    EXECUTE pg_catalog.format('CREATE ROLE %I WITH LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS INHERIT CONNECTION LIMIT -1 VALID UNTIL %L PASSWORD %L', role_name, 'infinity', role_verifier);
                END IF;
            EXCEPTION WHEN OTHERS THEN
                GET STACKED DIAGNOSTICS
                    failure_state = RETURNED_SQLSTATE,
                    failure_message = MESSAGE_TEXT,
                    failure_detail = PG_EXCEPTION_DETAIL,
                    failure_hint = PG_EXCEPTION_HINT;
                RAISE EXCEPTION USING
                    ERRCODE = failure_state,
                    MESSAGE = pg_catalog.format('Creating or altering the role %I failed: %s', role_name, failure_message),
                    DETAIL = failure_detail,
                    HINT = failure_hint;
            END;

            -- The role owns nothing in its database: what it made while an earlier design granted it CREATE (a schema, a table,
            -- a trigger function) survives the revoke below, and code on it would run as whoever touches it, the administrator
            -- too, should a migration adopt its schema. Large objects, the role's own default privileges and its temporary
            -- objects reach no other session.
            SELECT pg_catalog.string_agg(pg_catalog.pg_describe_object(d.classid, d.objid, d.objsubid), ', ' ORDER BY pg_catalog.pg_describe_object(d.classid, d.objid, d.objsubid))
              INTO owned_objects
              FROM pg_catalog.pg_shdepend AS d
             WHERE d.deptype = 'o'
               AND d.dbid = (SELECT oid FROM pg_catalog.pg_database WHERE datname = database_name)
               AND d.refclassid = 'pg_catalog.pg_authid'::pg_catalog.regclass
               AND d.refobjid = (SELECT oid FROM pg_catalog.pg_roles WHERE rolname = role_name)
               AND d.classid NOT IN ('pg_catalog.pg_largeobject'::pg_catalog.regclass, 'pg_catalog.pg_largeobject_metadata'::pg_catalog.regclass, 'pg_catalog.pg_default_acl'::pg_catalog.regclass)
               AND COALESCE((pg_catalog.pg_identify_object(d.classid, d.objid, d.objsubid)).schema, '') !~ '^pg_(toast_)?temp';
            IF owned_objects IS NOT NULL THEN
                RAISE EXCEPTION USING
                    ERRCODE = 'insufficient_privilege',
                    MESSAGE = pg_catalog.format('The role %I owns objects in the database %I, and must own nothing there: %s.', role_name, database_name, owned_objects),
                    HINT = 'It made them while it held CREATE. Inspect them, then drop them, or remove what it attached (triggers, rules, policies, functions) and REASSIGN OWNED BY the role TO the administrator, and run the migrations again (docs/adr/0005).';
            END IF;

            -- No other module's role may connect here; this one may and use temporary tables, and never create anything: a
            -- CREATE an earlier run granted is taken back, so the role owns no schema to attach code to.
            EXECUTE pg_catalog.format('REVOKE CONNECT ON DATABASE %I FROM PUBLIC', database_name);
            EXECUTE pg_catalog.format('GRANT CONNECT, TEMPORARY ON DATABASE %I TO %I', database_name, role_name);
            EXECUTE pg_catalog.format('REVOKE CREATE ON DATABASE %I FROM %I', database_name, role_name);

            -- PostgreSQL only warns when an administrator who neither owns the database nor is a member of its owner revokes
            -- or grants on it, and changes nothing; that must fail the run, not leave PUBLIC connected or the role locked out.
            IF NOT pg_catalog.has_database_privilege(role_name::name, database_name, 'CONNECT')
               OR NOT pg_catalog.has_database_privilege(role_name::name, database_name, 'TEMPORARY') THEN
                RAISE EXCEPTION USING
                    ERRCODE = 'insufficient_privilege',
                    MESSAGE = pg_catalog.format('Granting %I CONNECT and TEMPORARY on the database %I granted nothing.', role_name, database_name),
                    HINT = 'The administrator must own the database or be a member of its owner.';
            END IF;

            -- Nor may the role keep CREATE some other way (PUBLIC, or a role it was made a member of): the run fails rather
            -- than leave it able to create a schema of its own.
            IF pg_catalog.has_database_privilege(role_name::name, database_name, 'CREATE') THEN
                RAISE EXCEPTION USING
                    ERRCODE = 'insufficient_privilege',
                    MESSAGE = pg_catalog.format('The role %I still holds CREATE on the database %I after it was revoked.', role_name, database_name),
                    HINT = 'PUBLIC, or a role it is a member of, holds CREATE on the database: revoke it there.';
            END IF;

            IF EXISTS (
                SELECT FROM pg_catalog.pg_database AS d
                 CROSS JOIN LATERAL pg_catalog.aclexplode(COALESCE(d.datacl, pg_catalog.acldefault('d', d.datdba))) AS acl
                 WHERE d.datname = database_name AND acl.grantee = 0 AND acl.privilege_type = 'CONNECT') THEN
                RAISE EXCEPTION USING
                    ERRCODE = 'insufficient_privilege',
                    MESSAGE = pg_catalog.format('Revoking CONNECT on the database %I from PUBLIC revoked nothing.', database_name),
                    HINT = 'The administrator must own the database or be a member of its owner.';
            END IF;

            -- Nor may it create in any schema: a CREATE someone granted it by hand is taken back, on public too, which
            -- pg_database_owner owns and the grants below skip, and PUBLIC's (PostgreSQL before 15 grants it on public).
            FOR schema_name IN
                SELECT nspname FROM pg_catalog.pg_namespace
                 WHERE nspname !~ '^pg_' AND nspname <> 'information_schema'
                 ORDER BY nspname
            LOOP
                EXECUTE pg_catalog.format('REVOKE CREATE ON SCHEMA %I FROM %I', schema_name, role_name);
                IF EXISTS (
                    SELECT FROM pg_catalog.pg_namespace AS n
                     CROSS JOIN LATERAL pg_catalog.aclexplode(COALESCE(n.nspacl, pg_catalog.acldefault('n', n.nspowner))) AS acl
                     WHERE n.nspname = schema_name AND acl.grantee = 0 AND acl.privilege_type = 'CREATE') THEN
                    EXECUTE pg_catalog.format('REVOKE CREATE ON SCHEMA %I FROM PUBLIC', schema_name);
                END IF;
            END LOOP;

            SELECT pg_catalog.string_agg(pg_catalog.quote_ident(nspname), ', ' ORDER BY nspname) INTO creatable_schemas
              FROM pg_catalog.pg_namespace
             WHERE pg_catalog.has_schema_privilege(role_name::name, oid, 'CREATE');
            IF creatable_schemas IS NOT NULL THEN
                RAISE EXCEPTION USING
                    ERRCODE = 'insufficient_privilege',
                    MESSAGE = pg_catalog.format('The role %I still holds CREATE on these schemas after it was revoked: %s.', role_name, creatable_schemas),
                    HINT = 'A role it is a member of, or a grantor the administrator does not act for, holds it: revoke it there.';
            END IF;

            -- What the migrations made: every schema the administrator owns, whatever a module declares, but the one named
            -- after the administrator, which the MigrationRunner claims so that no role may take "$user" (AdministratorSchema).
            FOR schema_name IN
                SELECT nspname FROM pg_catalog.pg_namespace
                 WHERE nspowner = (SELECT oid FROM pg_catalog.pg_roles WHERE rolname = CURRENT_USER)
                   AND nspname <> CURRENT_USER
                   AND nspname NOT LIKE 'pg\_%'
                   AND nspname <> 'information_schema'
                 ORDER BY nspname
            LOOP
                EXECUTE pg_catalog.format('GRANT USAGE ON SCHEMA %I TO %I', schema_name, role_name);
                EXECUTE pg_catalog.format('GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA %I TO %I', schema_name, role_name);
                EXECUTE pg_catalog.format('GRANT USAGE, SELECT, UPDATE ON ALL SEQUENCES IN SCHEMA %I TO %I', schema_name, role_name);
                EXECUTE pg_catalog.format('GRANT EXECUTE ON ALL FUNCTIONS IN SCHEMA %I TO %I', schema_name, role_name);
                EXECUTE pg_catalog.format('ALTER DEFAULT PRIVILEGES FOR ROLE CURRENT_USER IN SCHEMA %I GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO %I', schema_name, role_name);
                EXECUTE pg_catalog.format('ALTER DEFAULT PRIVILEGES FOR ROLE CURRENT_USER IN SCHEMA %I GRANT USAGE, SELECT, UPDATE ON SEQUENCES TO %I', schema_name, role_name);
                EXECUTE pg_catalog.format('ALTER DEFAULT PRIVILEGES FOR ROLE CURRENT_USER IN SCHEMA %I GRANT EXECUTE ON FUNCTIONS TO %I', schema_name, role_name);

                -- The role may read EF Core's migration history, never change it: the next run would skip or repeat a
                -- migration. The grants above, and the default privileges on a history table a migration makes, give it
                -- write access first; this runs after the migrations of every run (MigrationRunner), so it is always taken
                -- back before the run ends.
                IF pg_catalog.to_regclass(pg_catalog.format('%I.%I', schema_name, '{{MigrationsHistory}}')) IS NOT NULL THEN
                    EXECUTE pg_catalog.format('REVOKE INSERT, UPDATE, DELETE, TRUNCATE ON TABLE %I.%I FROM %I', schema_name, '{{MigrationsHistory}}', role_name);
                END IF;
            END LOOP;
        END
        $ensure$
        """;

    private const string Settings = $"SELECT pg_catalog.set_config('{RoleSetting}', @role, true), pg_catalog.set_config('{VerifierSetting}', @verifier, true)";

    private const string RoleLock = "SELECT pg_catalog.pg_advisory_xact_lock(pg_catalog.hashtextextended('pharma-training:module-role:' || @role, 0::bigint))";

    /// <summary>
    /// Creates or updates the role <paramref name="application"/> logs in as, in its database, logged in as
    /// <paramref name="administrator"/>; both name the same database.
    /// </summary>
    public static Task EnsureAsync(
        string administrator,
        string application,
        CancellationToken cancellationToken) =>
        EnsureAsync(administrator, application, NullLogger.Instance, cancellationToken);

    /// <summary>
    /// Creates or updates the role <paramref name="application"/> logs in as, in its database, logged in as
    /// <paramref name="administrator"/>; both name the same database. What it could not close, it logs to
    /// <paramref name="logger"/>.
    /// </summary>
    public static async Task EnsureAsync(
        string administrator,
        string application,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        Ensure.That(logger).IsNotNull();
        Ensure.That(administrator).IsNotNullOrWhiteSpace();
        Ensure.That(application).IsNotNullOrWhiteSpace();

        var server = new NpgsqlConnectionStringBuilder(administrator);
        var role = new NpgsqlConnectionStringBuilder(application);
        Ensure.That(application)
            .Satisfies(
                _ => !string.IsNullOrWhiteSpace(role.Username),
                "The application connection string names no user.")
            .Satisfies(
                _ => !string.IsNullOrWhiteSpace(role.Password),
                "The application connection string holds no password.")
            .Satisfies(
                _ => role.Database is { } database && string.Equals(
                    database,
                    server.Database,
                    StringComparison.Ordinal),
                "The application connection string names another database than the administrator's.")
            .Satisfies(
                _ => !string.Equals(role.Username, server.Username, StringComparison.Ordinal),
                "The application connection string logs in as the administrator.");
        var username = role.Username ?? throw new InvalidOperationException("The guard above refuses a role without a user.");
        var password = role.Password ?? throw new InvalidOperationException("The guard above refuses a role without a password.");

        // A new salt each run, so pg_authid changes on every run while what the role may do does not.
        var verifier = ScramSha256Verifier.Of(password);

        await using var connection = new NpgsqlConnection(AdministratorSession.Pinned(administrator));
        await connection.OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        await using (var settings = new NpgsqlCommand(Settings, connection, transaction))
        {
            settings.Parameters.AddWithValue("role", username);
            settings.Parameters.AddWithValue("verifier", verifier);
            await settings.ExecuteNonQueryAsync(cancellationToken);
        }

        // Two init containers of one service may start together: the second waits here until the first has committed. A key
        // of the role's own, never the MigrationGate's, which the runner holds on another connection meanwhile.
        await using (var gate = new NpgsqlCommand(RoleLock, connection, transaction))
        {
            // However long the other run takes: the connection's command timeout must not end the wait, cancellation may.
            gate.CommandTimeout = 0;
            gate.Parameters.AddWithValue("role", username);
            await gate.ExecuteNonQueryAsync(cancellationToken);
        }

        await using (var ensure = new NpgsqlCommand(EnsureRole, connection, transaction))
        {
            await ensure.ExecuteNonQueryAsync(cancellationToken);
        }

        await MaintenanceDatabase.CloseToPublicAsync(connection, transaction, logger, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}

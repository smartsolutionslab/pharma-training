using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261209161412_AddAnnouncedSessionStarts : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // #679: every session start stored before its marker existed counts as announced, so the first pass of the sweep
        // of starts announces none of them again, days late: a start lost before this release stays lost, as ADR 0016
        // decided for completions. On a fresh database Marten's tables do not exist yet, and there is nothing to mark.
        migrationBuilder.Sql("""
            DO $$ BEGIN
              IF to_regclass('learning.mt_events') IS NOT NULL THEN
                INSERT INTO learning.announced_events (stream_id, stream_version, announced_at)
                SELECT stream_id, version, timestamp FROM learning.mt_events WHERE type = 'session_started'
                ON CONFLICT DO NOTHING;
              END IF;
            END $$;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Nothing: the backfilled markers cannot be told from the markers of announcements that left since, and removing
        // those would make the sweeps announce them again.
    }
}

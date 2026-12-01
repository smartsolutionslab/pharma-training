using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261201204626_AddPendingErasurePerson : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "person_id",
            schema: "organisation",
            table: "erasures",
            type: "uuid",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_erasures_person_id_pending",
            schema: "organisation",
            table: "erasures",
            column: "person_id",
            unique: true,
            filter: "person_id IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_erasures_requested_by_requested_at",
            schema: "organisation",
            table: "erasures",
            columns: new[] { "requested_by", "requested_at" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_erasures_person_id_pending",
            schema: "organisation",
            table: "erasures");

        migrationBuilder.DropIndex(
            name: "ix_erasures_requested_by_requested_at",
            schema: "organisation",
            table: "erasures");

        migrationBuilder.DropColumn(
            name: "person_id",
            schema: "organisation",
            table: "erasures");
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Infrastructure.Persistence;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Tests.Pharmacies;

/// <summary>
/// How a membership is stored, without a database: one row whose lifecycle columns are nullable, whatever shape the
/// Domain gives the lifecycle.
/// </summary>
public sealed class MembershipModelTests : IDisposable
{
    private static readonly string[] Columns =
    [
        "email character varying(254)?",
        "ended_at timestamp with time zone?",
        "id uuid",
        "invitation_expires_at timestamp with time zone?",
        "invitation_mailed_for integer?",
        "invitation_requested_at timestamp with time zone?",
        "invitation_version integer",
        "job_function character varying(20)",
        "name character varying(100)?",
        "person_id uuid?",
        "pharmacy_id uuid",
        "role character varying(20)",
        "started_at timestamp with time zone?",
        "status character varying(20)",
        "version integer",
        "xmin xid",
    ];

    private readonly OrganisationDbContext context = new OrganisationDbContextFactory().CreateDbContext([]);

    private IEntityType Memberships =>
        context.Model.FindEntityType(typeof(Membership)).ShouldNotBeNull("Membership is not mapped");

    [Fact]
    public void A_membership_is_stored_in_these_columns() =>
        Memberships.GetProperties()
            .Select(property => $"{property.GetColumnName()} {property.GetColumnType()}{(property.IsNullable ? "?" : "")}")
            .Order(StringComparer.Ordinal)
            .ShouldBe(Columns);

    /// <summary>A column mapped by a name the class does not have would be a shadow property: never read, never written.</summary>
    [Fact]
    public void Only_the_pharmacy_and_the_row_version_are_not_the_memberships_own() =>
        Memberships.GetProperties()
            .Where(property => property.IsShadowProperty())
            .Select(property => property.GetColumnName())
            .ShouldBe(["pharmacy_id", "xmin"], ignoreOrder: true);

    [Fact]
    public void An_address_and_a_person_are_unique_among_the_open_and_the_active_ones() =>
        Memberships.GetIndexes()
            .Where(index => index.IsUnique)
            .Select(index => $"{ColumnsOf(index)}: {index.GetFilter()}")
            .ShouldBe(
                ["pharmacy_id, email: status IN ('Invited', 'Active')", "pharmacy_id, person_id: status = 'Active'"],
                ignoreOrder: true);

    [Fact]
    public void The_model_needs_no_migration() => context.Database.HasPendingModelChanges().ShouldBeFalse();

    public void Dispose() => context.Dispose();

    private static string ColumnsOf(IIndex index) =>
        string.Join(", ", index.Properties.OfType<IReadOnlyProperty>().Select(property => property.GetColumnName()));
}

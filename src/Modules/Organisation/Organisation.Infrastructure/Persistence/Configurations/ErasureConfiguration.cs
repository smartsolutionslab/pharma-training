using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Infrastructure.Persistence.Configurations;

/// <summary>
/// The erasure log (#115): one row per request and one per module that completed its part. It holds the erased person's
/// id only while the erasure is pending (#514), in <c>person_id</c>, which a unique index filtered to non-null rows keeps
/// to one pending erasure per person; it never holds their name or address. An actor's erasures are indexed by when they
/// were requested, for the burst count every new erasure runs.
/// </summary>
public sealed class ErasureConfiguration : IEntityTypeConfiguration<Erasure>
{
    // The states' columns are the erasure's private properties, mapped and queried by these names; everyone else reads
    // them through Erasure.State and Erasure.ConfirmationState.
    internal const string Person = "Person";
    internal const string Confirmation = "Confirmation";
    internal const string ConfirmationHandledAt = "ConfirmationHandledAt";

    /// <summary>The shadow foreign key from a step to the erasure it belongs to.</summary>
    private const string ErasureId = "ErasureId";

    private const int EnumLength = 20;

    public void Configure(EntityTypeBuilder<Erasure> builder)
    {
        Ensure.That(builder).IsNotNull();

        builder.ToTable("erasures");
        builder.HasKey(erasure => erasure.Id);
        builder.Ignore(erasure => erasure.State);
        builder.Ignore(erasure => erasure.ConfirmationState);
        // The identifier and the value objects map to their backing values by convention (module.ddd-depth: strict).
        builder.Property(erasure => erasure.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(erasure => erasure.RequestedAt).HasColumnName("requested_at").IsRequired();
        builder.Property(erasure => erasure.RequestedBy).HasColumnName("requested_by").IsRequired();
        builder.Property<ErasureConfirmation>(Confirmation).HasColumnName("confirmation").HasConversion<string>().HasMaxLength(EnumLength).IsRequired();
        builder.Property<Timestamp?>(ConfirmationHandledAt).HasColumnName("confirmation_handled_at");
        // A redelivered confirmation and the step keycloak, which releases the person, race on this; the loser saves nothing
        // and retries. The other modules' steps do not: each is a row of its own (below).
        builder.HasRowVersion();
        // The person while the erasure is pending, NULL once its step keycloak is recorded (#539); two requests for one person at the
        // same instant both insert, and the index refuses the second (409 already-exists).
        builder.Property<PersonIdentifier?>(Person).HasColumnName("person_id");
        builder.HasIndex(Person)
            .IsUnique()
            .HasFilter("person_id IS NOT NULL")
            .HasDatabaseName("ix_erasures_person_id_pending");
        builder.HasIndex(erasure => new { erasure.RequestedBy, erasure.RequestedAt })
            .HasDatabaseName("ix_erasures_requested_by_requested_at");

        // The completed steps, one row each, owned by the erasure; a module completes its step once. The modules complete
        // theirs at about the same time, and nothing about the erasure depends on which came first, so a step races only
        // on its key, (erasure_id, module), and leaves the erasure's row version alone (#587).
        builder.OwnsMany(erasure => erasure.Steps, steps =>
        {
            steps.RacesOnlyOnItsOwnKey();
            steps.ToTable("erasure_steps");
            steps.WithOwner().HasForeignKey(ErasureId);
            steps.Property<ErasureIdentifier>(ErasureId).HasColumnName("erasure_id");
            steps.Property(step => step.Module).HasColumnName("module").HasMaxLength(ErasureModule.MaxLength).IsRequired();
            steps.Property(step => step.CompletedAt).HasColumnName("completed_at").IsRequired();
            steps.HasKey(ErasureId, nameof(ErasureStep.Module));
        });
        builder.Navigation(erasure => erasure.Steps)
            .HasField("steps")
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

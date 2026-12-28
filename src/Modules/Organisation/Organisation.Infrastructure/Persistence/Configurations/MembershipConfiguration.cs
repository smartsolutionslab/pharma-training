using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Infrastructure.Persistence.Configurations;

public sealed class MembershipConfiguration : IEntityTypeConfiguration<Membership>
{
    /// <summary>The shadow foreign key to the pharmacy a membership belongs to; the Domain keeps it in the aggregate.</summary>
    internal const string PharmacyId = "PharmacyId";

    // The lifecycle's columns are the membership's private properties, mapped and queried by these names; everyone else
    // reads them through Membership.State.
    internal const string Email = "Email";
    internal const string InvitationExpiresAt = "InvitationExpiresAt";
    internal const string Person = "Person";
    internal const string Name = "Name";
    internal const string StartedAt = "StartedAt";

    /// <summary>The shadow foreign key from an invitation link to the membership that holds it.</summary>
    private const string MembershipId = "MembershipId";

    private const int EnumLength = 20;

    public void Configure(EntityTypeBuilder<Membership> builder)
    {
        Ensure.That(builder).IsNotNull();

        builder.ToTable("memberships");
        builder.HasKey(membership => membership.Id);
        builder.Ignore(membership => membership.State);
        // An invitation's links and its mail record are checked against the membership's own row, not the pharmacy's: the
        // mail consumer saving them races only with a change to this invitation, never with a second invitation that loaded
        // the pharmacy before it (docs/adr/0037). Every other change under the pharmacy still moves the pharmacy's row.
        builder.HasRowVersion();
        // The identifier and the value objects map to their backing values by convention (module.ddd-depth: strict).
        builder.Property(membership => membership.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property<PharmacyIdentifier>(PharmacyId).HasColumnName("pharmacy_id").IsRequired();
        // None once a person's erasure forgot it (#115), and only on an ended or revoked row, which the unique index leaves out.
        builder.Property<EmailAddress?>(Email).HasColumnName("email").HasMaxLength(EmailAddress.MaxLength).IsRequired(false);
        // Rows from before versions were kept are each at their invitation's first version.
        builder.Property(membership => membership.InvitationVersion).HasColumnName("invitation_version").HasDefaultValue(InvitationVersion.First).IsRequired();
        // Rows from before versions were kept are each at version 1: no change was ever announced for them.
        builder.Property(membership => membership.Version).HasColumnName("version").HasDefaultValue(MembershipVersion.First).IsRequired();
        builder.Property<InvitationVersion?>("InvitationMailedFor").HasColumnName("invitation_mailed_for").ChangesOnlyItsOwnersRowVersion();
        builder.Property<Timestamp?>(InvitationExpiresAt).HasColumnName("invitation_expires_at");
        // When the newest invitation mail was requested, from which the renew cooldown runs; rows from before it was kept
        // have none, and so no cooldown (docs/adr/0004).
        builder.Property<Timestamp?>("InvitationRequestedAt").HasColumnName("invitation_requested_at");
        builder.Property<PersonIdentifier?>(Person).HasColumnName("person_id");
        builder.Property<DisplayName?>(Name).HasColumnName("name").HasMaxLength(DisplayName.MaxLength);
        builder.Property(membership => membership.JobFunction).HasColumnName("job_function").HasConversion<string>().HasMaxLength(EnumLength).IsRequired();
        builder.Property(membership => membership.Role).HasColumnName("role").HasConversion<string>().HasMaxLength(EnumLength).IsRequired();
        builder.Property(membership => membership.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(EnumLength).IsRequired();
        builder.Property<Timestamp?>(StartedAt).HasColumnName("started_at");
        builder.Property<Timestamp?>("EndedAt").HasColumnName("ended_at");

        builder.HasIndex(Person);
        builder.HasIndex(PharmacyId);
        // Uniqueness backed twice: Pharmacy.Invite refuses an address that is invited or active, and so does the database
        // for any writer past it. Statuses are stored as text, so the filter compares their names.
        builder.HasIndex(PharmacyId, Email).IsUnique().HasFilter("status IN ('Invited', 'Active')");
        // Backed twice: Pharmacy.AcceptInvitation refuses a person already active in the pharmacy (PersonAlreadyMember),
        // and so does the database. Ended and revoked rows are left out, so someone who left can be accepted again.
        builder.HasIndex(PharmacyId, Person).IsUnique().HasFilter("status = 'Active'");

        // The links of the invitation's current version, one row each, owned by the membership: a renewal, accept or
        // revoke that clears them deletes their rows.
        builder.OwnsMany(membership => membership.InvitationLinks, links =>
        {
            links.ToTable("invitation_links");
            links.WithOwner().HasForeignKey(MembershipId);
            links.Property<MembershipIdentifier>(MembershipId).HasColumnName("membership_id");
            links.Property(link => link.Hash).HasColumnName("token_hash").HasMaxLength(InvitationTokenHash.Length).IsRequired();
            links.HasKey(MembershipId, nameof(InvitationLink.Hash));

            // Backed twice: a token is 256 random bits, so no two links share a hash, and the database refuses one that would;
            // an accept finds the one membership a link opens by it.
            links.HasIndex(link => link.Hash).IsUnique();
            links.ChangesOnlyItsOwnersRowVersion();
        });
        builder.Navigation(membership => membership.InvitationLinks)
            .HasField("invitationLinks")
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

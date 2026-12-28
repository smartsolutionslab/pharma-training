using System.Diagnostics;
using System.Linq.Expressions;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.DTOs;

/// <summary>A membership as its pharmacy's management sees it: an active one as a member, an invited one as an invitation.</summary>
public static class MembershipMappings
{
    /// <summary>
    /// For an EF Core <c>Select</c> of Active memberships. What only that state holds is the membership's private
    /// storage, so Infrastructure passes how each of it is read; a row that lacks one is a bug, as for
    /// <see cref="Membership.State"/>.
    /// </summary>
    public static Expression<Func<Membership, PharmacyMemberDto>> ToPharmacyMemberDtoExpression(
        Expression<Func<Membership, PersonIdentifier?>> person,
        Expression<Func<Membership, DisplayName?>> name,
        Expression<Func<Membership, Timestamp?>> startedAt) =>
        membership => new PharmacyMemberDto(
            membership.Id.Value,
            Stored(person.Compile()(membership), membership.Id, MembershipStatus.Active, "Person").Value,
            Stored(name.Compile()(membership), membership.Id, MembershipStatus.Active, "Name").Value,
            membership.JobFunction.ToDto(),
            membership.Role.ToDto(),
            Stored(startedAt.Compile()(membership), membership.Id, MembershipStatus.Active, "StartedAt").Value);

    /// <summary>For an EF Core <c>Select</c> of Invited memberships, the state's own storage passed in the same way.</summary>
    public static Expression<Func<Membership, PharmacyInvitationDto>> ToPharmacyInvitationDtoExpression(
        Expression<Func<Membership, EmailAddress?>> email,
        Expression<Func<Membership, Timestamp?>> expiresAt) =>
        membership => new PharmacyInvitationDto(
            membership.Id.Value,
            Stored(email.Compile()(membership), membership.Id, MembershipStatus.Invited, "Email").Value,
            membership.JobFunction.ToDto(),
            membership.Role.ToDto(),
            Stored(
                expiresAt.Compile()(membership),
                membership.Id,
                MembershipStatus.Invited,
                "InvitationExpiresAt").Value);

    extension(Membership membership)
    {
        /// <summary>An Active membership as a member; any other status is a bug.</summary>
        public PharmacyMemberDto ToPharmacyMemberDto()
        {
            Ensure.That(membership).IsNotNull();

            if (membership.State is not ActiveMembership active)
            {
                throw new UnreachableException($"Membership {membership.Id.Value} is {membership.Status}, not an active member.");
            }

            return new PharmacyMemberDto(
                membership.Id.Value,
                active.Person.Value,
                active.Name.Value,
                membership.JobFunction.ToDto(),
                membership.Role.ToDto(),
                active.StartedAt.Value);
        }

        /// <summary>An Invited membership as an invitation; any other status is a bug.</summary>
        public PharmacyInvitationDto ToPharmacyInvitationDto()
        {
            Ensure.That(membership).IsNotNull();

            if (membership.State is not InvitedMembership invited)
            {
                throw new UnreachableException($"Membership {membership.Id.Value} is {membership.Status}, not an invitation.");
            }

            return new PharmacyInvitationDto(
                membership.Id.Value,
                invited.Email.Value,
                membership.JobFunction.ToDto(),
                membership.Role.ToDto(),
                invited.ExpiresAt.Value);
        }
    }

    /// <summary>Throws for a missing value; EF Core would answer <c>.Value</c> of one with null, and the list would show a gap.</summary>
    private static TValue Stored<TValue>(
        TValue? value,
        MembershipIdentifier id,
        MembershipStatus status,
        string column)
        where TValue : class =>
        value ?? throw new UnreachableException($"Membership {id.Value} is {status} but holds no {column}.");
}

using System.Diagnostics;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.DTOs;

/// <summary>A membership as its pharmacy's management sees it: an active one as a member, an invited one as an invitation.</summary>
public static class MembershipMappings
{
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
}

using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Tests.Pharmacies;

/// <summary>
/// Reads a membership through its state: as the one state a test expects, failing the test for any other, or what it
/// holds in whatever state it is, none where that state holds no such thing.
/// </summary>
internal static class MembershipStates
{
    extension(Membership membership)
    {
        public InvitedMembership Invited() =>
            membership.State is InvitedMembership invited ? invited : throw membership.IsNot("invited");

        public ActiveMembership Active() =>
            membership.State is ActiveMembership active ? active : throw membership.IsNot("active");

        public EndedMembership Ended() =>
            membership.State is EndedMembership ended ? ended : throw membership.IsNot("ended");

        public RevokedMembership Revoked() =>
            membership.State is RevokedMembership revoked ? revoked : throw membership.IsNot("revoked");

        public PersonIdentifier? Person() => membership.State switch
        {
            ActiveMembership active => active.Person,
            EndedMembership ended => ended.Person,
            InvitedMembership or RevokedMembership => null,
        };

        public DisplayName? Name() => membership.State switch
        {
            ActiveMembership active => active.Name,
            EndedMembership ended => ended.Name,
            InvitedMembership or RevokedMembership => null,
        };

        public EmailAddress? Email() => membership.State switch
        {
            InvitedMembership invited => invited.Email,
            ActiveMembership active => active.Email,
            EndedMembership ended => ended.Email,
            RevokedMembership revoked => revoked.Email,
        };

        private ShouldAssertException IsNot(string expected) =>
            new($"The membership should be {expected} but is {membership.Status}.");
    }
}

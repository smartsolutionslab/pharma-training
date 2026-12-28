namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

/// <summary>Where a membership stands, with what it holds there and nothing else; a new state fails the build until it is handled.</summary>
public union MembershipState(
    InvitedMembership,
    ActiveMembership,
    EndedMembership,
    RevokedMembership);

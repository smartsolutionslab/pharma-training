using System.Diagnostics.CodeAnalysis;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Api.Endpoints;

/// <summary>The values the body names, made by their factories; what a refused one answers is the endpoint's to say.</summary>
internal static class AcceptOrganisationInvitationRequestMappings
{
    extension(AcceptOrganisationInvitationRequest request)
    {
        public bool TryToInvitationToken([NotNullWhen(true)] out InvitationToken? invitationToken) =>
            InvitationToken.TryFrom(request.Token, out invitationToken);
    }
}

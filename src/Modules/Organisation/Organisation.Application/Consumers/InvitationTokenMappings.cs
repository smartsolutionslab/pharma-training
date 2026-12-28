using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Mail;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Consumers;

internal static class InvitationTokenMappings
{
    extension(InvitationToken token)
    {
        /// <summary>The page that accepts the invitation; the token stands in the fragment, which a browser never sends to a server.</summary>
        public InvitationPageLink ToInvitationPageLink(IFrontendLinks links) =>
            InvitationPageLink.From(links.LinkTo($"/invitations/accept#token={token.Value}"));
    }
}

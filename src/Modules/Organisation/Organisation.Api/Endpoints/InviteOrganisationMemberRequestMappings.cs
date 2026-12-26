using System.Diagnostics.CodeAnalysis;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Api.Endpoints;

/// <summary>The values the body names, made by their factories; what a refused one answers is the endpoint's to say.</summary>
internal static class InviteOrganisationMemberRequestMappings
{
    extension(InviteOrganisationMemberRequest request)
    {
        public bool TryToEmailAddress([NotNullWhen(true)] out EmailAddress? emailAddress) =>
            EmailAddress.TryFrom(request.Email, out emailAddress);
    }
}

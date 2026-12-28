using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Commands.RequestErasure;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Api.Endpoints;

internal static class RequestOrganisationErasureRequestMappings
{
    extension(RequestOrganisationErasureRequest request)
    {
        /// <summary>The empty Guid is no person's: the factory refuses it, which the host answers with 400 <c>invalid-argument</c>.</summary>
        public RequestErasure ToRequestErasure(OrganisationCaller caller) =>
            new(PersonIdentifier.From(request.PersonId), PersonIdentifier.From(caller.Person));
    }
}

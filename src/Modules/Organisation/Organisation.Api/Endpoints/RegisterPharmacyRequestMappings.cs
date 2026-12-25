using System.Diagnostics.CodeAnalysis;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Api.Endpoints;

/// <summary>The values the body names, made by their factories; what a refused one answers is the endpoint's to say.</summary>
internal static class RegisterPharmacyRequestMappings
{
    extension(RegisterPharmacyRequest request)
    {
        public bool TryToPharmacyName([NotNullWhen(true)] out PharmacyName? pharmacyName) =>
            PharmacyName.TryFrom(request.Name, out pharmacyName);
    }
}

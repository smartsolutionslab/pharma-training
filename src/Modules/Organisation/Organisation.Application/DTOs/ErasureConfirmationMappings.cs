using System.Diagnostics;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.DTOs;

/// <summary>An erasure's confirmation becomes the state its endpoints name here, and only here (#512).</summary>
public static class ErasureConfirmationMappings
{
    public static OrganisationErasureConfirmation ToDto(this ErasureConfirmation confirmation) => confirmation switch
    {
        ErasureConfirmation.Pending => OrganisationErasureConfirmation.Pending,
        ErasureConfirmation.Mailed => OrganisationErasureConfirmation.Mailed,
        ErasureConfirmation.NoAddress => OrganisationErasureConfirmation.NoAddress,
        ErasureConfirmation.Refused => OrganisationErasureConfirmation.Refused,
        _ => throw new UnreachableException($"Undefined erasure confirmation {confirmation}."),
    };
}

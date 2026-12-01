using System.Text.Json.Serialization;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.DTOs;

/// <summary>What became of an erasure's confirmation mail, as the module's endpoints name it; travels by name.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<OrganisationErasureConfirmation>))]
public enum OrganisationErasureConfirmation
{
    Pending,
    Mailed,
    NoAddress,
    Refused,
}

using System.Diagnostics.CodeAnalysis;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Api.Endpoints;

/// <summary>The values the body names, made by their factories; what a refused one answers is the endpoint's to say.</summary>
internal static class ChangeComplianceAssignmentRequestMappings
{
    extension(ChangeComplianceAssignmentRequest request)
    {
        public bool TryToChangeReason([NotNullWhen(true)] out ChangeReason? changeReason) =>
            ChangeReason.TryFrom(request.Reason, out changeReason);
    }
}

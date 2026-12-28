using SmartSolutionsLab.PharmaTraining.Contracts.Compliance;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Consumers;

/// <summary>What Organisation reads from <see cref="ComplianceErasureCompletedV1"/>, as its own values; one a value refuses is thrown by its factory.</summary>
internal static class ComplianceErasureCompletedV1Mappings
{
    extension(ComplianceErasureCompletedV1 message)
    {
        public ErasureIdentifier ToErasureIdentifier() => ErasureIdentifier.From(message.ErasureId);
    }
}

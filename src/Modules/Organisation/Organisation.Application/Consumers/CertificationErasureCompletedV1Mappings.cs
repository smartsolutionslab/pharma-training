using SmartSolutionsLab.PharmaTraining.Contracts.Certification;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Consumers;

/// <summary>What Organisation reads from <see cref="CertificationErasureCompletedV1"/>, as its own values; one a value refuses is thrown by its factory.</summary>
internal static class CertificationErasureCompletedV1Mappings
{
    extension(CertificationErasureCompletedV1 message)
    {
        public ErasureIdentifier ToErasureIdentifier() => ErasureIdentifier.From(message.ErasureId);
    }
}

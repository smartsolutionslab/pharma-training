using SmartSolutionsLab.PharmaTraining.Contracts.Learning;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Consumers;

/// <summary>What Organisation reads from <see cref="LearningErasureCompletedV1"/>, as its own values; one a value refuses is thrown by its factory.</summary>
internal static class LearningErasureCompletedV1Mappings
{
    extension(LearningErasureCompletedV1 message)
    {
        public ErasureIdentifier ToErasureIdentifier() => ErasureIdentifier.From(message.ErasureId);
    }
}

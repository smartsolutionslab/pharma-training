using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Consumers;

/// <summary>What Organisation reads from <see cref="EditorialErasureCompletedV1"/>, as its own values; one a value refuses is thrown by its factory.</summary>
internal static class EditorialErasureCompletedV1Mappings
{
    extension(EditorialErasureCompletedV1 message)
    {
        public ErasureIdentifier ToErasureIdentifier() => ErasureIdentifier.From(message.ErasureId);
    }
}

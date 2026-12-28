using SmartSolutionsLab.PharmaTraining.Contracts.Organisation;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Consumers;

/// <summary>What Organisation reads from <see cref="ErasureConfirmationMailRequestedV1"/>, as its own values; one a value refuses is thrown by its factory.</summary>
internal static class ErasureConfirmationMailRequestedV1Mappings
{
    extension(ErasureConfirmationMailRequestedV1 message)
    {
        public ErasureIdentifier ToErasureIdentifier() => ErasureIdentifier.From(message.ErasureId);

        public PersonIdentifier ToPersonIdentifier() => PersonIdentifier.From(message.PersonId);
    }
}

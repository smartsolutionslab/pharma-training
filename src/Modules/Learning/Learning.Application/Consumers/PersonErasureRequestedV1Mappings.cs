using SmartSolutionsLab.PharmaTraining.Contracts.Organisation;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.ReadModels;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.Consumers;

/// <summary>What Learning reads from <see cref="PersonErasureRequestedV1"/>, as its own values; one a value refuses is thrown by its factory.</summary>
internal static class PersonErasureRequestedV1Mappings
{
    extension(PersonErasureRequestedV1 message)
    {
        public PersonIdentifier ToPersonIdentifier() => PersonIdentifier.From(message.PersonId);

        /// <summary>The person's tombstone, set at Learning's clock.</summary>
        public ErasedPersonCopy ToErasedPersonCopy(Timestamp erasedAt) =>
            new() { PersonId = PersonIdentifier.From(message.PersonId), ErasedAt = erasedAt };
    }
}

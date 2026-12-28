using SmartSolutionsLab.PharmaTraining.Contracts.Organisation;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Consumers;

/// <summary>What Editorial reads from <see cref="PersonErasureRequestedV1"/>, as its own values; one a value refuses is thrown by its factory.</summary>
internal static class PersonErasureRequestedV1Mappings
{
    extension(PersonErasureRequestedV1 message)
    {
        public PersonIdentifier ToPersonIdentifier() => PersonIdentifier.From(message.PersonId);
    }
}

using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Members;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Api;

/// <summary>The caller as Compliance's own person. The token's subject is never the empty Guid, so the factory never refuses it.</summary>
public static class ComplianceCallerMappings
{
    extension(ComplianceCaller caller)
    {
        public PersonIdentifier ToPersonIdentifier()
        {
            Ensure.That(caller).IsNotNull();

            return PersonIdentifier.From(caller.Person);
        }
    }
}

using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Api;

/// <summary>The caller as Assessment's own learner. The token's subject is never the empty Guid, so the factory never refuses it.</summary>
public static class AssessmentCallerMappings
{
    extension(AssessmentCaller caller)
    {
        public PersonIdentifier ToPersonIdentifier()
        {
            Ensure.That(caller).IsNotNull();

            return PersonIdentifier.From(caller.Person);
        }
    }
}

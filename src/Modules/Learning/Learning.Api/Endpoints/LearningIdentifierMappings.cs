using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Api.Endpoints;

/// <summary>
/// The ids a route or a body names, as Learning's own. None of them may be the empty Guid, which the factory throws on; an
/// endpoint that answers it differently refuses it before.
/// </summary>
internal static class LearningIdentifierMappings
{
    extension(Guid id)
    {
        public LearningSessionIdentifier ToLearningSessionIdentifier() => LearningSessionIdentifier.From(id);
    }
}

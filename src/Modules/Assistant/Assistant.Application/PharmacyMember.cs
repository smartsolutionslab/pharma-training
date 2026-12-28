using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Assignments;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;

/// <summary>
/// An active member of a pharmacy, as far as resolving a name needs: who they are and their name, null once the person
/// is erased (#115).
/// </summary>
public sealed record PharmacyMember(
    PersonIdentifier PersonId,
    LearnerName? Name);

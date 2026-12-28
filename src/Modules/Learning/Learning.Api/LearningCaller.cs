using System.Security.Claims;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Identity;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Api;

/// <summary>
/// Reads the calling learner from the access token's subject (<see cref="SubjectClaims.SubjectId"/>).
/// </summary>
public static class LearningCaller
{
    public static PersonIdentifier? PersonOf(ClaimsPrincipal user)
    {
        Ensure.That(user).IsNotNull();

        if (user.SubjectId() is { } person) return PersonIdentifier.From(person);

        return null;
    }
}

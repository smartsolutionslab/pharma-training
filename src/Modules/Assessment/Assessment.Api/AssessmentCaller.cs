using System.Security.Claims;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Identity;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Api;

/// <summary>
/// Reads the calling learner from the access token's subject (<see cref="SubjectClaims.SubjectId"/>).
/// </summary>
public static class AssessmentCaller
{
    public static PersonIdentifier? PersonOf(ClaimsPrincipal user)
    {
        Ensure.That(user).IsNotNull();

        return user.SubjectId() is { } person ? PersonIdentifier.From(person) : null;
    }
}

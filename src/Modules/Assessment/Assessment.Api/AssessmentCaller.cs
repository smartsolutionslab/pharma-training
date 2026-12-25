using System.Security.Claims;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Identity;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Api;

/// <summary>
/// Reads the calling learner from the access token's subject (<see cref="SubjectClaims.SubjectId"/>).
/// </summary>
public static class AssessmentCaller
{
    public static Option<PersonId> PersonOf(ClaimsPrincipal user)
    {
        Ensure.That(user).IsNotNull();

        if (user.SubjectId() is { } person) return Option<PersonId>.Some(PersonId.From(person));

        return Option<PersonId>.None;
    }
}

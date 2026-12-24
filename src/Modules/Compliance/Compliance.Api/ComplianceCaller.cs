using System.Security.Claims;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Identity;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Members;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Api;

/// <summary>
/// Reads the caller from the access token's subject (<see cref="SubjectClaims.SubjectId"/>).
/// </summary>
public static class ComplianceCaller
{
    public static Option<PersonId> PersonOf(ClaimsPrincipal user)
    {
        Ensure.That(user).IsNotNull();

        if (user.SubjectId() is { } person) return Option<PersonId>.Some(PersonId.From(person));

        return Option<PersonId>.None;
    }
}

using System.Security.Claims;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Identity;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Members;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Api;

/// <summary>
/// Reads the caller from the access token's subject (<see cref="SubjectClaims.SubjectId"/>).
/// </summary>
public static class ComplianceCaller
{
    public static PersonIdentifier? PersonOf(ClaimsPrincipal user)
    {
        Ensure.That(user).IsNotNull();

        return user.SubjectId() is { } person ? PersonIdentifier.From(person) : null;
    }
}

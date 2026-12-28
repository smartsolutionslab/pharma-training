using System.Security.Claims;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Identity;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Certificates;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Api;

/// <summary>
/// Reads the calling person from the access token's subject (<see cref="SubjectClaims.SubjectId"/>).
/// </summary>
public static class CertificationCaller
{
    public static PersonId? PersonOf(ClaimsPrincipal user)
    {
        Ensure.That(user).IsNotNull();

        if (user.SubjectId() is { } person) return PersonId.From(person);

        return null;
    }
}

using System.Security.Claims;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Identity;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Api;

/// <summary>
/// Reads the calling editor from the access token's subject (<see cref="SubjectClaims.SubjectId"/>).
/// The display name comes from <c>name</c>, or <see cref="ClaimTypes.Name"/>, never from the user name.
/// </summary>
public static class EditorialCaller
{
    public static PersonIdentifier? PersonOf(ClaimsPrincipal user)
    {
        Ensure.That(user).IsNotNull();

        return user.SubjectId() is { } person ? PersonIdentifier.From(person) : null;
    }

    /// <summary>
    /// The caller's display name, to record with an approval (#205) or a return (#220). A missing, blank or too long name, or one holding a
    /// character a reader cannot see or that turns the text around (see <see cref="ReviewerName"/>), is no name; there is
    /// no fallback to <c>preferred_username</c>.
    /// </summary>
    public static ReviewerName? NameOf(ClaimsPrincipal user)
    {
        Ensure.That(user).IsNotNull();

        var name = new[] { "name", ClaimTypes.Name }
            .Select(type => user.FindFirst(type)?.Value)
            .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
        return ReviewerName.TryFrom(name, out var reviewer) ? reviewer : null;
    }
}

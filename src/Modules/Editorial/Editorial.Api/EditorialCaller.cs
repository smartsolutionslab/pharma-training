using System.Security.Claims;
using System.Text.Json.Serialization;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Identity;
using Microsoft.AspNetCore.Http;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Api;

/// <summary>
/// Who calls: the person the access token names (<see cref="SubjectClaims.SubjectId"/>), and the display name it
/// carries in <c>name</c>, or <see cref="ClaimTypes.Name"/>, never the user name. An endpoint takes it as a parameter and
/// passes it to the request's mapping, which makes the module's own values of it. It binds nothing where the token names
/// no person, which the host answers with 400; the module's group refuses such a token before, with 403
/// <c>editorial.identity-incomplete</c>. It is a parameter only, bare: never a member of a request, which a client fills.
/// </summary>
[JsonConverter(typeof(NotFromJson<EditorialCaller>))]
public sealed record EditorialCaller(
    Guid Person,
    string? Name)
{
    public static ValueTask<EditorialCaller?> BindAsync(HttpContext context)
    {
        Ensure.That(context).IsNotNull();

        var user = context.User;
        var name = new[] { "name", ClaimTypes.Name }
            .Select(type => user.FindFirst(type)?.Value)
            .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
        var caller = user.SubjectId() is { } person
            ? new EditorialCaller(person, name)
            : null;
        return ValueTask.FromResult(caller);
    }
}

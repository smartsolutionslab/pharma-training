using System.Text.Json.Serialization;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Identity;
using Microsoft.AspNetCore.Http;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Api;

/// <summary>
/// Who calls: the person the access token names (<see cref="SubjectClaims.SubjectId"/>). An endpoint takes it as a
/// parameter and passes it to the request's mapping, which makes the module's own identifier of it. It binds nothing
/// where the token names no person, which the host answers with 400; the module's group refuses such a token before.
/// It is a parameter only, bare: never a member of a request, which a client fills.
/// </summary>
[JsonConverter(typeof(NotFromJson<CertificationCaller>))]
public sealed record CertificationCaller(Guid Person)
{
    public static ValueTask<CertificationCaller?> BindAsync(HttpContext context)
    {
        Ensure.That(context).IsNotNull();

        var caller = context.User.SubjectId() is { } person
            ? new CertificationCaller(person)
            : null;
        return ValueTask.FromResult(caller);
    }
}

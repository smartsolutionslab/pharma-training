using System.Reflection;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Identity;
using Microsoft.AspNetCore.Http;

namespace SmartSolutionsLab.PharmaTraining.Identity.Tests;

/// <summary>
/// A caller a module's Api project binds from the token, as an endpoint parameter. Behind a group that requires a person
/// it is always bound: authorization refused a token without one before the endpoint bound anything.
/// </summary>
public sealed record Caller(Guid Person)
{
    public static ValueTask<Caller?> BindAsync(
        HttpContext context,
        ParameterInfo parameter)
    {
        Ensure.That(context).IsNotNull();

        var person = context.User.SubjectId()
            ?? throw new InvalidOperationException("A caller was bound for a token that names no person; its group requires one.");
        return ValueTask.FromResult<Caller?>(new Caller(person));
    }
}

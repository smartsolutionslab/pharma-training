using System.Security.Claims;
using System.Text.Json;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Api;
using Microsoft.AspNetCore.Http;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Tests;

/// <summary>The caller an endpoint of the module takes: the person the token names, or nothing where it names none.</summary>
public class AssistantCallerBindingTests
{
    [Fact]
    public async Task The_caller_is_the_person_the_token_names()
    {
        var person = Guid.CreateVersion7();

        // The identity provider's SubjectClaims reads what its tokens hold: a subject, or an object id and a scope.
        var request = Request(("sub", $"{person}"), ("oid", $"{person}"), ("scp", "access"));
        var caller = await AssistantCaller.BindAsync(request);

        caller.ShouldBe(new AssistantCaller(person));
    }

    [Fact]
    public async Task A_token_that_names_no_person_binds_no_caller()
    {
        var caller = await AssistantCaller.BindAsync(Request(("name", "developer")));

        caller.ShouldBeNull();
    }

    [Fact]
    public void A_request_body_never_says_who_calls()
    {
        var body = """{ "Person": "0198c8a8-6a4e-7d0c-9c55-0c4f3a1e2b7d" }""";

        Should.Throw<JsonException>(() => JsonSerializer.Deserialize<AssistantCaller>(body));
    }

    private static DefaultHttpContext Request(params (string Type, string Value)[] claims)
    {
        var identity = new ClaimsIdentity("test");
        foreach (var (type, value) in claims)
        {
            // Not named: a module may be called Claim.
            identity.AddClaim(new(type, value));
        }

        return new() { User = new ClaimsPrincipal(identity) };
    }
}

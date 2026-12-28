using System.Security.Claims;
using System.Text.Json;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Api;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;
using Microsoft.AspNetCore.Http;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Tests;

public class AssessmentCallerTests
{
    private const string Subject = "019ab0c4-6f3e-7d21-9c4b-2e5f8a1d3b70";

    [Theory]
    [InlineData("sub", Subject, true)]
    [InlineData(ClaimTypes.NameIdentifier, Subject, true)]
    [InlineData(null, null, false)]
    [InlineData("sub", "not-a-guid", false)]
    [InlineData("sub", "00000000-0000-0000-0000-000000000000", false)]
    public async Task The_caller_is_the_subject_when_it_is_a_guid(
        string? type,
        string? subject,
        bool isPerson)
    {
        List<Claim> claims = [new("name", "Erika Mustermann")];
        if (type is not null && subject is not null)
        {
            claims.Add(new Claim(type, subject));
        }

        var claimsPrincipal = new ClaimsPrincipal(new ClaimsIdentity(
            claims,
            authenticationType: "Bearer"));
        var context = new DefaultHttpContext { User = claimsPrincipal };
        var caller = await AssessmentCaller.BindAsync(context);

        (caller?.ToPersonIdentifier()).ShouldBe(isPerson ? PersonIdentifier.From(Guid.Parse(Subject)) : null);
    }

    [Fact]
    public void A_request_body_never_says_who_calls()
    {
        var body = $$"""{ "Person": "{{Subject}}" }""";

        Should.Throw<JsonException>(() => JsonSerializer.Deserialize<AssessmentCaller>(body));
    }
}

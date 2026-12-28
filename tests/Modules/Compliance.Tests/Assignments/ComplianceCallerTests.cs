using System.Security.Claims;
using System.Text.Json;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Api;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Members;
using Microsoft.AspNetCore.Http;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Tests.Assignments;

/// <summary>The caller is the access token's subject, under its own name or mapped to the name identifier, when it is a Guid other than the empty one.</summary>
public class ComplianceCallerTests
{
    private const string Subject = "019ab0c4-6f3e-7d21-9c4b-2e5f8a1d3b70";

    [Fact]
    public async Task A_subject_that_is_a_guid_is_the_person()
    {
        var person = await PersonOfAsync(Caller(new Claim("sub", Subject)));

        person.ShouldNotBeNull();
        person.ShouldBe(PersonIdentifier.From(Guid.Parse(Subject)));
    }

    [Fact]
    public async Task A_mapped_name_identifier_is_read_too()
    {
        var person = await PersonOfAsync(Caller(new Claim(ClaimTypes.NameIdentifier, Subject)));

        person.ShouldNotBeNull();
        person.ShouldBe(PersonIdentifier.From(Guid.Parse(Subject)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-a-guid")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public async Task A_missing_blank_non_guid_or_empty_subject_is_no_person(string? subject)
    {
        List<Claim> claims = [];
        if (subject is not null)
        {
            claims.Add(new Claim("sub", subject));
        }

        var person = await PersonOfAsync(Caller([.. claims]));

        person.ShouldBeNull();
    }

    [Fact]
    public async Task No_context_is_a_bug()
    {
        await Should.ThrowAsync<GuardException>(async () => await ComplianceCaller.BindAsync(null!));
    }

    [Fact]
    public void A_request_body_never_says_who_calls()
    {
        var body = $$"""{ "Person": "{{Subject}}" }""";

        Should.Throw<JsonException>(() => JsonSerializer.Deserialize<ComplianceCaller>(body));
    }

    private static async Task<PersonIdentifier?> PersonOfAsync(ClaimsPrincipal user)
    {
        var context = new DefaultHttpContext { User = user };
        var caller = await ComplianceCaller.BindAsync(context);

        return caller?.ToPersonIdentifier();
    }

    private static ClaimsPrincipal Caller(params Claim[] claims)
    {
        IEnumerable<Claim> otherClaims = [new Claim("name", "Erika Mustermann"), .. claims];

        return new(new ClaimsIdentity(otherClaims, authenticationType: "Bearer"));
    }
}

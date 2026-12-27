using System.Security.Claims;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Identity;

namespace SmartSolutionsLab.PharmaTraining.Identity.Tests;

/// <summary>The person a token names: its subject, a Guid other than the empty one, under its own name or the one the handler maps it to.</summary>
public class SubjectIdTests
{
    private static readonly Guid Person = Guid.CreateVersion7();

    [Fact]
    public void The_subject_is_the_person_the_token_names()
    {
        User(("sub", Person.ToString())).SubjectId().ShouldBe(Person);
    }

    [Fact]
    public void A_subject_the_handler_mapped_to_the_name_identifier_is_read_too()
    {
        User((ClaimTypes.NameIdentifier, Person.ToString())).SubjectId().ShouldBe(Person);
    }

    [Theory]
    [InlineData("")]
    [InlineData("developer")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public void A_subject_that_is_no_guid_or_the_empty_one_names_no_person(string subject)
    {
        User(("sub", subject)).SubjectId().ShouldBeNull();
    }

    [Fact]
    public void A_token_without_a_subject_names_no_person()
    {
        User(("name", "developer")).SubjectId().ShouldBeNull();
    }

    [Theory]
    [InlineData("preferred_username", "service-account-billing-sync")]
    [InlineData("client_id", "billing-sync")]
    public void An_applications_own_token_names_no_person(
        string type,
        string value)
    {
        var application = User(("sub", "0198c8a8-6a4e-7d0c-9c55-0c4f3a1e2b7d"), (type, value));

        application.IsApplication().ShouldBeTrue();
        application.SubjectId().ShouldBeNull();
    }

    [Fact]
    public void A_person_is_no_application()
    {
        var person = User(("sub", $"{Person}"), ("preferred_username", "developer"), ("azp", "shop-web"));

        person.IsApplication().ShouldBeFalse();
    }

    private static ClaimsPrincipal User(params (string Type, string Value)[] claims) =>
        new(new ClaimsIdentity(claims.Select(claim => new Claim(claim.Type, claim.Value)), "test"));
}

using System.Security.Claims;
using System.Text.Json;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Api;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using Microsoft.AspNetCore.Http;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;

public class EditorialCallerTests
{
    private static readonly Guid Subject = Guid.CreateVersion7();

    /// <summary>A name claim that is no reviewer's name: none at all, empty, blank, a character too long, holding a nul.</summary>
    public static TheoryData<string?> UnfitNames => [(string?)null, string.Empty, "   ", new string(
        'a',
        101), "a\0b", "\u200B", "Emma\u202EEditor", "Emma\nEditor"];

    [Fact]
    public async Task The_person_is_read_from_the_tokens_subject() =>
        (await PersonOfAsync(User(("sub", Subject.ToString())))).ShouldBe(PersonIdentifier.From(Subject));

    [Fact]
    public async Task The_person_is_read_from_the_subject_the_handler_mapped() =>
        (await PersonOfAsync(User((ClaimTypes.NameIdentifier, Subject.ToString())))).ShouldBe(PersonIdentifier.From(Subject));

    [Theory]
    [InlineData(null)]
    [InlineData("not-a-guid")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public async Task Without_a_subject_that_is_a_guid_there_is_no_person(string? subject)
    {
        List<(string Type, string Value)> claims = [("name", "Erika Editor")];
        if (subject is not null)
        {
            claims.Add(("sub", subject));
        }

        (await PersonOfAsync(User([.. claims]))).ShouldBeNull();
    }

    [Fact]
    public async Task The_reviewers_name_is_read_from_the_tokens_name_claim() =>
        (await NameOfAsync(User(
            ("sub", Subject.ToString()),
            ("name", "Emma Editor")))).ShouldBe(ReviewerName.From("Emma Editor"));

    [Fact]
    public async Task The_reviewers_name_is_read_from_the_name_the_handler_mapped() =>
        (await NameOfAsync(User(
            ("sub", Subject.ToString()),
            (ClaimTypes.Name, "Emma Editor")))).ShouldBe(ReviewerName.From("Emma Editor"));

    [Fact]
    public async Task The_reviewers_name_is_read_trimmed() =>
        (await NameOfAsync(User(
            ("sub", Subject.ToString()),
            ("name", "  Emma Editor ")))).ShouldNotBeNull().Value.ShouldBe("Emma Editor");

    [Theory]
    [MemberData(nameof(UnfitNames))]
    public async Task Without_a_name_claim_that_fits_there_is_no_reviewers_name(string? name)
    {
        List<(string Type, string Value)> claims = [("sub", Subject.ToString())];
        if (name is not null)
        {
            claims.Add(("name", name));
        }

        (await NameOfAsync(User([.. claims]))).ShouldBeNull();
    }

    /// <summary>A blank <c>name</c> claim does not hide a fitting name the handler mapped to <see cref="ClaimTypes.Name"/>.</summary>
    [Fact]
    public async Task A_blank_name_claim_falls_through_to_the_name_the_handler_mapped() =>
        (await NameOfAsync(User(
            ("sub", Subject.ToString()),
            ("name", "  "),
            (ClaimTypes.Name, "Emma Editor")))).ShouldBe(ReviewerName.From("Emma Editor"));

    /// <summary>The issue refuses a missing name rather than replacing it: the user name is no display name (#205).</summary>
    [Fact]
    public async Task A_user_name_alone_is_no_reviewers_name() =>
        (await NameOfAsync(User(
            ("sub", Subject.ToString()),
            ("preferred_username", "editor")))).ShouldBeNull();

    [Fact]
    public async Task No_context_is_a_bug()
    {
        await Should.ThrowAsync<GuardException>(async () => await EditorialCaller.BindAsync(null!));
    }

    [Fact]
    public void A_request_body_never_says_who_calls()
    {
        var body = $$"""{ "Person": "{{Subject}}", "Name": "Emma Editor" }""";

        Should.Throw<JsonException>(() => JsonSerializer.Deserialize<EditorialCaller>(body));
    }

    private static async Task<PersonIdentifier?> PersonOfAsync(ClaimsPrincipal user)
    {
        var context = new DefaultHttpContext { User = user };
        var caller = await EditorialCaller.BindAsync(context);

        return caller?.ToPersonIdentifier();
    }

    private static async Task<ReviewerName?> NameOfAsync(ClaimsPrincipal user)
    {
        var context = new DefaultHttpContext { User = user };
        var caller = await EditorialCaller.BindAsync(context);

        return caller is not null && caller.TryToReviewerName(out var name) ? name : null;
    }

    private static ClaimsPrincipal User(params (string Type, string Value)[] claims) =>
        new(new ClaimsIdentity(
            claims.Select(claim => new Claim(claim.Type, claim.Value)),
            authenticationType: "Bearer"));
}

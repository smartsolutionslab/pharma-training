using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using static SmartSolutionsLab.PharmaTraining.Integration.Tests.EditorialWorkflow;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// #503: an editor sets a draft's description through the edge (<c>PUT /editorial/course-versions/{id}/description</c>):
/// 1 to 500 characters of plain text, stored trimmed and read back with the version; anything else is refused with the
/// module's code, and only a draft takes one.
/// </summary>
[Collection(EditorialDrafts.Name)]
[Trait("Module", "Editorial")]
public class EditorialCourseDetailsTests(AspireFixture aspire)
{
    private const string Teaser = "Was die Apotheke täglich für saubere Hände tut.\nZwei kurze Absätze sind erlaubt.";

    public static TheoryData<string> InvalidBodies { get; } =
    [
        "{\"description\":\"\"}",
        "{\"description\":\"   \"}",
        "{\"description\":null}",
        "{}",
        $"{{\"description\":\"{new string('a', 501)}\"}}",
        "{\"description\":\"Hände \\u202Ewaschen\"}",
        "{\"description\":\"Hände\\u200Bwaschen\"}",
        "{\"description\":\"Hände\\u0000waschen\"}",
    ];

    [Fact]
    public async Task A_description_set_on_a_draft_is_read_back_with_the_version_trimmed()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");
        var id = await CreateAsync(client, cancellationToken);

        using var set = await PutDescriptionAsync(client, id, new { description = $"  {Teaser}  " }, cancellationToken);

        set.StatusCode.ShouldBe(HttpStatusCode.NoContent, await set.Content.ReadAsStringAsync(cancellationToken));
        (await DescriptionOfAsync(client, id, cancellationToken)).ShouldBe(Teaser);
    }

    [Fact]
    public async Task A_draft_without_a_description_is_read_with_none()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");
        var id = await CreateAsync(client, cancellationToken);

        (await DescriptionOfAsync(client, id, cancellationToken)).ShouldBeNull();
    }

    [Fact]
    public async Task A_second_description_replaces_the_first()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");
        var id = await CreateAsync(client, cancellationToken);
        using var first = await PutDescriptionAsync(client, id, new { description = Teaser }, cancellationToken);
        first.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        using var second = await PutDescriptionAsync(
            client,
            id,
            new { description = "Händehygiene, kurz erklärt." },
            cancellationToken);

        second.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await DescriptionOfAsync(client, id, cancellationToken)).ShouldBe("Händehygiene, kurz erklärt.");
    }

    [Theory]
    [MemberData(nameof(InvalidBodies))]
    public async Task A_description_that_is_blank_too_long_missing_or_not_plain_text_is_refused_with_the_modules_code(string body)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");
        var id = await CreateAsync(client, cancellationToken);

        using var refused = await PutRawDescriptionAsync(client, id, body, cancellationToken);

        refused.StatusCode.ShouldBe(
            HttpStatusCode.BadRequest,
            await refused.Content.ReadAsStringAsync(cancellationToken));
        (await CodeOfAsync(refused, cancellationToken)).ShouldBe("editorial.invalid-description");
        (await DescriptionOfAsync(client, id, cancellationToken)).ShouldBeNull();
    }

    [Fact]
    public async Task Five_hundred_characters_are_a_description()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");
        var id = await CreateAsync(client, cancellationToken);
        var longest = new string('a', 500);

        using var set = await PutDescriptionAsync(client, id, new { description = longest }, cancellationToken);

        set.StatusCode.ShouldBe(HttpStatusCode.NoContent, await set.Content.ReadAsStringAsync(cancellationToken));
        (await DescriptionOfAsync(client, id, cancellationToken)).ShouldBe(longest);
    }

    [Fact]
    public async Task A_version_in_review_keeps_its_description()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");
        var draft = await ReadyToSubmitAsync(client, cancellationToken);
        using (var described = await PutDescriptionAsync(
            client,
            draft.Id,
            new { description = Teaser },
            cancellationToken))
        {
            described.StatusCode.ShouldBe(
                HttpStatusCode.NoContent,
                await described.Content.ReadAsStringAsync(cancellationToken));
        }

        await SubmitAsync(client, draft.Id, cancellationToken);

        using var refused = await PutDescriptionAsync(
            client,
            draft.Id,
            new { description = "Etwas anderes." },
            cancellationToken);

        refused.StatusCode.ShouldBe(
            HttpStatusCode.Conflict,
            await refused.Content.ReadAsStringAsync(cancellationToken));
        (await CodeOfAsync(refused, cancellationToken)).ShouldBe("editorial.not-a-draft");
        (await DescriptionOfAsync(client, draft.Id, cancellationToken)).ShouldBe(Teaser);
    }

    [Fact]
    public async Task An_unknown_version_and_the_empty_guid_are_not_found()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");

        using var unknown = await PutDescriptionAsync(
            client,
            Guid.CreateVersion7(),
            new { description = Teaser },
            cancellationToken);
        using var empty = await PutDescriptionAsync(
            client,
            Guid.Empty,
            new { description = Teaser },
            cancellationToken);

        unknown.StatusCode.ShouldBe(
            HttpStatusCode.NotFound,
            await unknown.Content.ReadAsStringAsync(cancellationToken));
        (await CodeOfAsync(unknown, cancellationToken)).ShouldBe("editorial.course-version-not-found");
        empty.StatusCode.ShouldBe(HttpStatusCode.NotFound, await empty.Content.ReadAsStringAsync(cancellationToken));
        (await CodeOfAsync(empty, cancellationToken)).ShouldBe("editorial.course-version-not-found");
    }

    private static Uri DescriptionPath(Guid id) => new(
        $"/editorial/course-versions/{id}/description",
        UriKind.Relative);

    private static Task<HttpResponseMessage> PutDescriptionAsync(
        HttpClient client,
        Guid id,
        object body,
        CancellationToken cancellationToken) =>
        client.PutAsJsonAsync(DescriptionPath(id), body, cancellationToken);

    private static Task<HttpResponseMessage> PutRawDescriptionAsync(
        HttpClient client,
        Guid id,
        string body,
        CancellationToken cancellationToken) =>
        client.PutAsync(
            DescriptionPath(id),
            new StringContent(body, Encoding.UTF8, "application/json"),
            cancellationToken);

    private static async Task<Guid> CreateAsync(
        HttpClient client,
        CancellationToken cancellationToken)
    {
        using var created = await client.PostAsJsonAsync(
            new Uri("/editorial/courses", UriKind.Relative),
            new { title = $"Hygiene {Guid.CreateVersion7()}" },
            cancellationToken);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        return await created.Content.ReadFromJsonAsync<Guid>(cancellationToken);
    }

    /// <summary>The version's <c>description</c> as the edge answers it, null when the property is null; a missing property fails.</summary>
    private static async Task<string?> DescriptionOfAsync(
        HttpClient client,
        Guid id,
        CancellationToken cancellationToken)
    {
        var json = await client.GetStringAsync(
            new Uri($"/editorial/course-versions/{id}", UriKind.Relative),
            cancellationToken);
        using var document = JsonDocument.Parse(json);
        document.RootElement.TryGetProperty(
            "description",
            out var description).ShouldBeTrue($"GET /editorial/course-versions/{id} answered no description: {json}");
        return description.ValueKind == JsonValueKind.Null ? null : description.GetString();
    }
}

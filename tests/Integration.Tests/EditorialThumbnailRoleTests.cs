using System.Net;
using System.Net.Http.Json;
using static SmartSolutionsLab.PharmaTraining.Integration.Tests.EditorialThumbnails;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// #503: the three thumbnail routes require the policy editorial.edit, which the realm role editor holds: an editor
/// reaches each of them, a signed-in user without the role is forbidden, and a caller without a token is unauthorized.
/// </summary>
[Collection(EditorialDrafts.Name)]
[Trait("Module", "Editorial")]
public class EditorialThumbnailRoleTests(AspireFixture aspire)
{
    [Fact]
    public async Task An_editor_requests_an_upload_url()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");
        var id = (await EditorialWorkflow.ReadyToSubmitAsync(client, cancellationToken)).Id;

        using var requested = await client.PostAsJsonAsync(
            VersionPath(id, "thumbnail-uploads"),
            new { type = "Png" },
            cancellationToken);

        await ShouldAnswerAsync(requested, HttpStatusCode.OK, cancellationToken);
    }

    [Fact]
    public async Task An_editor_sets_a_thumbnail()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");
        var id = (await EditorialWorkflow.ReadyToSubmitAsync(client, cancellationToken)).Id;
        var upload = await RequestUploadAsync(client, id, "Png", cancellationToken);
        await PutBlobAsync(upload, SmallPng, cancellationToken);

        using var set = await SetThumbnailAsync(client, id, upload.BlobName, cancellationToken);

        await ShouldAnswerAsync(set, HttpStatusCode.NoContent, cancellationToken);
    }

    [Fact]
    public async Task An_editor_removes_a_thumbnail()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");
        var id = (await EditorialWorkflow.ReadyToSubmitAsync(client, cancellationToken)).Id;

        using var removed = await client.DeleteAsync(VersionPath(id, "thumbnail"), cancellationToken);

        await ShouldAnswerAsync(removed, HttpStatusCode.NoContent, cancellationToken);
    }

    [Theory]
    [InlineData("POST", "thumbnail-uploads")]
    [InlineData("PUT", "thumbnail")]
    [InlineData("DELETE", "thumbnail")]
    public async Task A_visitor_is_forbidden(
        string method,
        string route)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("visitor");
        using var request = Request(method, route);

        using var response = await client.SendAsync(request, cancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("POST", "thumbnail-uploads")]
    [InlineData("PUT", "thumbnail")]
    [InlineData("DELETE", "thumbnail")]
    public async Task An_anonymous_caller_is_unauthorized(
        string method,
        string route)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = aspire.CreateHostClient();
        using var request = Request(method, route);

        using var response = await client.SendAsync(request, cancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private static HttpRequestMessage Request(
        string method,
        string route)
    {
        var id = Guid.CreateVersion7();
        return new HttpRequestMessage(new HttpMethod(method), VersionPath(id, route))
        {
            Content = (method, route) switch
            {
                ("POST", "thumbnail-uploads") => JsonContent.Create(new { type = "Png" }),
                ("PUT", "thumbnail") => JsonContent.Create(new { file = $"course-versions/{id:D}/thumbnails/{Guid.CreateVersion7():D}.png" }),
                _ => null,
            },
        };
    }
}

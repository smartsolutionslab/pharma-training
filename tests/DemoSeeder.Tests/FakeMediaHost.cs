using System.Net;

namespace SmartSolutionsLab.PharmaTraining.DemoSeeder.Tests;

/// <summary>
/// The stock CDNs (<c>videos.pexels.com</c>, <c>images.pexels.com</c>, <c>cdn.pixabay.com</c>) and a test's media mirror,
/// answering the bytes a test serves at an exact URL, query included. An origin serves once anything is served there; a
/// URL of that origin nothing was served at answers 404.
/// </summary>
public sealed class FakeMediaHost
{
    private readonly Dictionary<string, Served> served = [with(StringComparer.Ordinal)];

    /// <summary>Answers the bytes at the URL, with the content type, to every GET.</summary>
    public void Serve(
        Uri url,
        IReadOnlyList<byte> content,
        string contentType) => served[url.AbsoluteUri] = new Served(HttpStatusCode.OK, [.. content], contentType);

    /// <summary>Answers 200 at the URL with the content type's headers, then a body that never comes (review of #574).</summary>
    public void Stall(
        Uri url,
        string contentType) => served[url.AbsoluteUri] = new Served(HttpStatusCode.OK, [], contentType, Stalls: true);

    /// <summary>Answers the status at the URL, with no content.</summary>
    public void Answer(
        Uri url,
        HttpStatusCode status) => served[url.AbsoluteUri] = new Served(status, [], "text/plain");

    /// <summary>Whether the origin (scheme, host and port) is one this fake serves.</summary>
    public bool Serves(Uri origin) => served.Keys.Any(url => new Uri(url).GetLeftPart(UriPartial.Authority) == origin.GetLeftPart(UriPartial.Authority));

    internal HttpResponseMessage Handle(HttpRequestMessage request)
    {
        var url = request.RequestUri?.AbsoluteUri ?? string.Empty;
        if (request.Method != HttpMethod.Get || !served.TryGetValue(url, out var answer))
        {
            return new HttpResponseMessage(request.Method == HttpMethod.Get ? HttpStatusCode.NotFound : HttpStatusCode.MethodNotAllowed);
        }

        HttpContent content = answer.Stalls ? new StreamContent(new StallingStream()) : new ByteArrayContent(answer.Content);
        var response = new HttpResponseMessage(answer.Status) { Content = content };
        response.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(answer.ContentType);
        return response;
    }

    private sealed record Served(
        HttpStatusCode Status,
        byte[] Content,
        string ContentType,
        bool Stalls = false);
}

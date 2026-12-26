using System.Net;
using Microsoft.Extensions.Time.Testing;

namespace SmartSolutionsLab.PharmaTraining.DemoSeeder.Tests;

/// <summary>
/// The application as the seeder sees it, behind one <see cref="HttpMessageHandler"/>: the edge (every module under
/// <c>/api</c>), Keycloak (sign-in and the admin API) and Mailpit, each at its own loopback origin, the blob storage
/// Editorial's upload URLs point at (<see cref="Storage"/>) and the stock CDNs a test serves media at (<see cref="Media"/>),
/// recorded as <c>blob</c> and <c>media</c>. Every request is
/// recorded with the fake clock's time; a request no part has a route for answers 501, so the test names it.
/// </summary>
public sealed class FakeApplication : HttpMessageHandler
{
    public static readonly Uri EdgeUrl = new("http://localhost:5100");

    public static readonly Uri KeycloakUrl = new("http://localhost:8080");

    public static readonly Uri MailpitUrl = new("http://localhost:8025");

    public static readonly Uri WebOrigin = new("http://localhost:5173");

    /// <summary>Staging's edge, as the staging workflow names it (vars.FRONTEND_URL): the same fake edge at an https origin.</summary>
    public static readonly Uri StagingEdgeUrl = new("https://staging.example.com");

    /// <summary>Staging's Keycloak behind the auth proxy (vars.X1_KEYCLOAK_URL): the same fake Keycloak at an https origin.</summary>
    public static readonly Uri StagingKeycloakUrl = new("https://auth.staging.example.com");

    /// <summary>Staging's Mailpit (vars.X1_MAILPIT_URL): the same fake Mailpit at an https origin.</summary>
    public static readonly Uri StagingMailpitUrl = new("https://mailpit.staging.example.com");

    private readonly Lock gate = new();

    private readonly List<RecordedRequest> requests = [];

    private readonly List<Failure> failures = [];

    private readonly List<Thrown> thrown = [];

    private readonly FakeTimeProvider time;

    public FakeApplication(FakeTimeProvider time)
    {
        this.time = time;
        Identity = new FakeKeycloak();
        Mail = new FakeMailpit(time);
        Storage = new FakeStorage();
        Media = new FakeMediaHost();
        Api = new FakeEdge(Identity, Mail, Storage, time);
    }

    public FakeKeycloak Identity { get; }

    public FakeMailpit Mail { get; }

    public FakeEdge Api { get; }

    public FakeStorage Storage { get; }

    public FakeMediaHost Media { get; }

    public IReadOnlyList<RecordedRequest> Requests
    {
        get
        {
            lock (gate)
            {
                return [.. requests];
            }
        }
    }

    /// <summary>The requests to the edge, in order.</summary>
    public IReadOnlyList<RecordedRequest> EdgeRequests => [.. Requests.Where(request => request.Origin == "edge")];

    /// <summary>The requests to the blob storage, in order.</summary>
    public IReadOnlyList<RecordedRequest> BlobRequests => [.. Requests.Where(request => request.Origin == "blob")];

    /// <summary>The requests to the media hosts (the stock CDNs or a mirror), in order.</summary>
    public IReadOnlyList<RecordedRequest> MediaRequests => [.. Requests.Where(request => request.Origin == "media")];

    /// <summary>Forgets the requests recorded so far; the application's state stays.</summary>
    public void Forget()
    {
        lock (gate)
        {
            requests.Clear();
        }
    }

    /// <summary>
    /// The next request with the method whose path (the edge's without <c>/api</c>) matches the template, after
    /// <paramref name="after"/> such requests have been answered as usual, answers 500 once and changes nothing: a run
    /// that stops there.
    /// </summary>
    public void FailOnce(
        HttpMethod method,
        string template,
        int after = 0)
    {
        lock (gate)
        {
            failures.Add(new Failure(method.Method, template, after));
        }
    }

    /// <summary>
    /// The next request with the method whose path (the edge's without <c>/api</c>) matches the template throws
    /// <paramref name="exception"/> from the handler, once, and changes nothing: a timeout (HttpClient's
    /// <see cref="TaskCanceledException"/>) or another exception the run did not expect at that step.
    /// </summary>
    public void ThrowOnce(
        HttpMethod method,
        string template,
        Exception exception)
    {
        lock (gate)
        {
            thrown.Add(new Thrown(method.Method, template, exception));
        }
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        ReadOnlyMemory<byte> content = request.Content is null ? [] : await request.Content.ReadAsByteArrayAsync(cancellationToken);
        var body = System.Text.Encoding.UTF8.GetString(content.Span);
        var uri = request.RequestUri ?? throw new InvalidOperationException("A request without a URI.");
        var origin = new Uri(uri.GetLeftPart(UriPartial.Authority));
        var cookie = request.Headers.TryGetValues(
            "Cookie",
            out var cookies) ? string.Join("; ", cookies) : string.Empty;
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (header, values) in request.Headers.Concat(request.Content?.Headers ?? Enumerable.Empty<KeyValuePair<string, IEnumerable<string>>>()))
        {
            headers[header] = string.Join(", ", values);
        }
        lock (gate)
        {
            var name = origin == EdgeUrl || origin == StagingEdgeUrl ? "edge"
                : origin == KeycloakUrl || origin == StagingKeycloakUrl ? "keycloak"
                : origin == MailpitUrl || origin == StagingMailpitUrl ? "mailpit"
                : origin == new Uri(Storage.Origin.GetLeftPart(UriPartial.Authority)) ? "blob"
                : Media.Serves(origin) ? "media"
                : origin.ToString();
            var path = name == "edge" && uri.AbsolutePath.StartsWith(
                "/api/",
                StringComparison.Ordinal) ? uri.AbsolutePath[4..] : uri.AbsolutePath;
            var throwing = thrown.FirstOrDefault(each => each.Method == request.Method.Method && FakeRoute.TryMatch(
                each.Template,
                path,
                out _));
            if (throwing is not null)
            {
                thrown.Remove(throwing);
                var recordedRequest = new RecordedRequest(
                    name,
                    request.Method.Method,
                    path,
                    uri.Query,
                    throwing.Template,
                    null,
                    body,
                    cookie,
                    time.GetUtcNow(),
                    0)
                { Address = uri, Headers = headers, Content = content };
                requests.Add(recordedRequest);
                throw throwing.Exception;
            }

            var failure = failures.FirstOrDefault(each => each.Method == request.Method.Method && FakeRoute.TryMatch(
                each.Template,
                path,
                out _));
            FakeAnswer answer;
            if (failure is not null && failure.After == 0)
            {
                failures.Remove(failure);
                answer = new FakeAnswer(
                    failure.Template,
                    null,
                    new HttpResponseMessage(HttpStatusCode.InternalServerError));
            }
            else
            {
                if (failure is not null)
                {
                    failure.After--;
                }

                answer = name switch
                {
                    "edge" => Api.Handle(request, body),
                    "keycloak" => Identity.Handle(request, body, cookie),
                    "mailpit" => Mail.Handle(request),
                    "blob" => new FakeAnswer(string.Empty, null, Storage.Handle(request, content)),
                    "media" => new FakeAnswer(string.Empty, null, Media.Handle(request)),
                    _ => new FakeAnswer(string.Empty, null, FakeResponses.Unscripted(request)),
                };
            }

            var otherRecordedRequest = new RecordedRequest(
                name,
                request.Method.Method,
                path,
                uri.Query,
                answer.Route,
                answer.User,
                body,
                cookie,
                time.GetUtcNow(),
                (int)answer.Response.StatusCode)
            { Address = uri, Headers = headers, Content = content };
            requests.Add(otherRecordedRequest);
            return answer.Response;
        }
    }

    private sealed class Failure(
        string method,
        string template,
        int after)
    {
        public string Method { get; } = method;

        public string Template { get; } = template;

        public int After { get; set; } = after;
    }

    private sealed record Thrown(
        string Method,
        string Template,
        Exception Exception);
}

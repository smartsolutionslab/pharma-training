namespace SmartSolutionsLab.PharmaTraining.DemoSeeder.Tests;

/// <summary>
/// A request the fake answered: where it went (edge, keycloak or mailpit), its method, path and query, the route template
/// that matched it (the edge's without <c>/api</c>), the signed-in user it carried, its body, its cookies, the fake
/// clock's time when it was answered and the status it was answered with; also its full address, its headers (the
/// request's and its content's, by name in any case) and its raw content, for the blob storage and the media hosts.
/// </summary>
public sealed record RecordedRequest(
    string Origin,
    string Method,
    string Path,
    string Query,
    string Route,
    string? User,
    string Body,
    string Cookie,
    DateTimeOffset At,
    int Status)
{
    public bool IsWrite => Method is "POST" or "PUT" or "PATCH" or "DELETE";

    /// <summary>The request's absolute URL, query included.</summary>
    public Uri? Address { get; init; }

    /// <summary>The request's and its content's headers, each name to its values joined with a comma.</summary>
    public IReadOnlyDictionary<string, string> Headers { get; init; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>The request's content as bytes.</summary>
    public ReadOnlyMemory<byte> Content { get; init; }

    public override string ToString() => $"{Method} {Origin} {Path}{Query} as {User ?? "-"} -> {Status}";
}

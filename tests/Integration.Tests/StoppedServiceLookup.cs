using Aspire.Hosting.ApplicationModel;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// Which stop refuses a request before it is sent (#580, #584). Only a request to the edge's address is looked at: while
/// the edge itself is stopped, any such request finds the edge's last stop; otherwise its first path segment names the
/// service, after an optional leading <c>api</c> segment (the edge's <c>ApiPrefix</c>), both in any letter case, and finds that service's last stop
/// while its host is stopped. A path that names no service, a host that runs again, or a request elsewhere finds nothing.
/// </summary>
internal static class StoppedServiceLookup
{
    private const string ApiSegment = "api";

    public static ServiceStop? StopFor(
        Uri request,
        Uri? edgeAddress,
        string edge,
        IReadOnlyCollection<string> services,
        IReadOnlyDictionary<string, string> states,
        IEnumerable<ServiceStop> stops)
    {
        if (edgeAddress is null
            || !request.IsAbsoluteUri
            || Uri.Compare(
                request,
                edgeAddress,
                UriComponents.SchemeAndServer,
                UriFormat.Unescaped,
                StringComparison.OrdinalIgnoreCase) != 0)
        {
            return null;
        }

        if (IsStopped(edge, services, states)) return stops.LastOrDefault(stop => stop.Service == edge);

        // The edge matches its prefix (UsePathBase) and a module's route in any letter case, so the lookup does too, and names
        // the service as the resource is named.
        var segments = request.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var segment = segments.Length > 1 && string.Equals(
            segments[0],
            ApiSegment,
            StringComparison.OrdinalIgnoreCase) ? segments[1] : segments.FirstOrDefault();
        var service = services.FirstOrDefault(name => string.Equals(name, segment, StringComparison.OrdinalIgnoreCase));
        if (service is null || !IsStopped(service, services, states)) return null;

        return stops.LastOrDefault(stop => stop.Service == service);
    }

    private static bool IsStopped(
        string service,
        IReadOnlyCollection<string> services,
        IReadOnlyDictionary<string, string> states) =>
        services.Contains(service, StringComparer.Ordinal)
        && states.TryGetValue(service, out var state)
        && KnownResourceStates.TerminalStates.Contains(state);
}

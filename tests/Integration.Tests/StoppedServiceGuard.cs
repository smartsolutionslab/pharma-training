namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// Refuses, before it is sent, a request whose path names a service whose host has stopped (#580): the edge routes
/// <c>/{service}/...</c> to that service, so the request could only fail, after the client's retries. The stop it names
/// comes from <paramref name="stopOf"/>, which answers the service's last stop while its host is stopped and nothing once
/// it runs again, so a test that stops a host on purpose and starts it again (ComplianceRestart) is not hindered after.
/// </summary>
internal sealed class StoppedServiceGuard(Func<Uri, ServiceStop?> stopOf) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        if (request.RequestUri is { } uri && stopOf(uri) is { } stop)
        {
            throw new ServiceStoppedException(
                $"Service host {stop.Service} stopped: {stop.State}, exit code {stop.ExitCode?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "none"}, at {stop.At:O}; {request.Method} {uri.AbsolutePath} was not sent (#580). Memory then: {stop.Memory}.");
        }

        return base.SendAsync(request, cancellationToken);
    }
}

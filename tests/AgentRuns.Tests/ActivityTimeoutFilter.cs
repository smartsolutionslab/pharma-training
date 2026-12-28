using Yarp.ReverseProxy.Configuration;
using Yarp.ReverseProxy.Forwarder;

namespace SmartSolutionsLab.PharmaTraining.AgentRuns.Tests;

/// <summary>Gives the edge's clusters an activity timeout a test can wait for; without one, YARP's 100 seconds hold.</summary>
public sealed class ActivityTimeoutFilter(TimeSpan? timeout) : IProxyConfigFilter
{
    public ValueTask<ClusterConfig> ConfigureClusterAsync(
        ClusterConfig cluster,
        CancellationToken cancel)
    {
        Ensure.That(cluster).IsNotNull();

        var configured = cluster with { HttpRequest = new ForwarderRequestConfig { ActivityTimeout = timeout } };
        return ValueTask.FromResult(configured);
    }

    public ValueTask<RouteConfig> ConfigureRouteAsync(
        RouteConfig route,
        ClusterConfig? cluster,
        CancellationToken cancel) => ValueTask.FromResult(route);
}

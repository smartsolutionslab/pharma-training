using System.Net;
using System.Net.Sockets;
using System.Text;

namespace SmartSolutionsLab.PharmaTraining.AgentRuns.Tests;

/// <summary>A service that never says <c>100 Continue</c>, nor anything else.</summary>
public sealed class SilentService : IDisposable
{
    private readonly TcpListener listener = new(IPAddress.Loopback, 0);

    public SilentService() => listener.Start();

    public Uri Address => new("http://" + listener.LocalEndpoint);

    /// <summary>What comes over one connection until the sender closes it.</summary>
    public async Task<string> ReceiveAsync(CancellationToken cancellationToken)
    {
        using var client = await listener.AcceptTcpClientAsync(cancellationToken);
        using var reader = new StreamReader(client.GetStream(), Encoding.UTF8);
        return await reader.ReadToEndAsync(cancellationToken);
    }

    public void Dispose() => listener.Dispose();
}

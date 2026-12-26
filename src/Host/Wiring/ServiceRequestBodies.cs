using System.Reflection;
using Microsoft.AspNetCore.Server.Kestrel.Core;

[assembly: HostingStartup(typeof(Microsoft.AspNetCore.Builder.ServiceRequestBodies))]

namespace Microsoft.AspNetCore.Builder;

/// <summary>
/// A service host reads at most <see cref="MaxRequestBodyBytes"/> of a request's body unless its route says otherwise
/// (#750): Kestrel's default, 30 000 000 bytes, let every route without a cap of its own bind that much before its own
/// checks ran. 1 MiB is the edge's buffer for a body of unknown length (ADR 0021). A route keeps a lower cap of its own
/// (<c>RequestSizeLimitAttribute</c>), and one that needs more raises its own the same way. A limit configured as
/// <c>Kestrel:Limits:MaxRequestBodySize</c> takes its place. The edge compiles src/Host too and is left as it is: only
/// an assembly that runs a module (<see cref="ServiceModule"/>) is limited.
/// </summary>
/// <remarks>
/// It is a hosting startup of the service host's own assembly, which ASP.NET Core runs while it builds every web host,
/// so no service host's generated <c>Program.cs</c> needs a line for it.
/// </remarks>
public sealed class ServiceRequestBodies : IHostingStartup
{
    /// <summary>1 MiB: the most of a request's body a service host reads on a route without a cap of its own.</summary>
    public const long MaxRequestBodyBytes = 1_048_576;

    private const string ConfiguredLimit = "Kestrel:Limits:MaxRequestBodySize";

    public void Configure(IWebHostBuilder builder)
    {
        Ensure.That(builder).IsNotNull();

        if (!RunsAModule(typeof(ServiceRequestBodies).Assembly)) return;

        builder.ConfigureServices(services => services.AddOptions<KestrelServerOptions>()
            .Configure<IConfiguration>((kestrel, configuration) => kestrel.Limits.MaxRequestBodySize =
                configuration.GetValue<long?>(ConfiguredLimit) ?? MaxRequestBodyBytes));
    }

    /// <summary>Whether the assembly is a service host's: it carries the module name ServiceModule reads.</summary>
    private static bool RunsAModule(Assembly assembly)
    {
        Ensure.That(assembly).IsNotNull();

        return assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Any(metadata => metadata.Key == "ModuleName");
    }
}

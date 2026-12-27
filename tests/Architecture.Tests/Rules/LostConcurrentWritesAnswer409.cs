using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

/// <summary>
/// A write PostgreSQL refused because a concurrent one won answers <c>409</c> with the code <c>concurrency-conflict</c>,
/// bare or wrapped, in every host. It starts each host's web server, but nothing else, in Development and in Production,
/// and sends requests that throw each such error behind the host's own middleware, so a host that stops calling
/// <c>AddConcurrencyConflictResponses()</c> or <c>UseExceptionHandler()</c> fails here rather than answering 500 to a
/// request that may be sent again.
/// </summary>
public sealed class LostConcurrentWritesAnswer409 : IArchitectureRule
{
    private const string Code = "concurrency-conflict";

    private const string ProbePath = "/__refused-write";

    private static readonly string[] States = ["40001", "40P01", "55P03"];

    private static readonly string[] Forms = ["bare", "wrapped"];

    public string Description => $"Every host answers a write PostgreSQL refused for a concurrent one (40001, 40P01, 55P03) with 409 {Code}.";

    public RuleScope Scope(ArchitectureModel model) => ServiceHostEntryPoints.Scope;

    public IEnumerable<string> Violations(ArchitectureModel model)
    {
        Ensure.That(model).IsNotNull();

        return [.. Unanswered(Environments.Development)
            .Concat(Unanswered(Environments.Production))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)];
    }

    private static List<string> Unanswered(string environment) =>
        [.. ServiceHostEntryPoints.All.SelectMany(entryPoint => Unanswered(entryPoint, environment))];

    private static List<string> Unanswered(
        Type entryPoint,
        string environment)
    {
        using var host = (IServedHost)Activator.CreateInstance(
            typeof(ServedHost<>).MakeGenericType(entryPoint),
            environment)!;
        using var client = host.CreateClient();
        var name = "src/Services/" + entryPoint.Assembly.GetName().Name!.Split('.')[^2] + "/Host";
        return Unanswered(client, name, environment);
    }

    private static List<string> Unanswered(
        HttpClient client,
        string host,
        string environment)
    {
        List<string> violations = [];
        foreach (var state in States)
        {
            foreach (var form in Forms)
            {
                var answer = Answer(client, $"{ProbePath}/{state}/{form}");
                if (answer is not null)
                {
                    violations.Add($"{host} ({environment}) answers PostgreSQL's {state} ({form}) with {answer}, not 409 {Code}: a write that lost to a concurrent one may succeed when sent again. Keep builder.Services.AddConcurrencyConflictResponses(); and app.UseExceptionHandler(); in its Program.cs.");
                }
            }
        }

        return violations;
    }

    /// <summary>What is wrong with the host's answer to a request that throws, or null when it is 409 with the code.</summary>
    private static string? Answer(
        HttpClient client,
        string path)
    {
        try
        {
            using var response = client.PostAsync(path, content: null).GetAwaiter().GetResult();
            var body = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            var status = (int)response.StatusCode;
            if (status != StatusCodes.Status409Conflict) return $"{status}";

            var namesTheCode = body.Contains($"\"code\":\"{Code}\"", StringComparison.Ordinal);
            return namesTheCode ? null : $"409 without the code {Code}";
        }
        catch (Exception exception) when (CarriesTheRefusal(exception))
        {
            // The test server hands an exception nothing handled back to the caller: in a real host, a 500.
            return "500: nothing handled the exception";
        }
    }

    private static bool CarriesTheRefusal(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException) return true;
        }

        return false;
    }

    /// <summary>Throws the error the path names behind the host's whole pipeline, where no endpoint answers it first.</summary>
    private sealed class RefusedWriteProbe : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            next(app);
            app.Run(context => throw Refused(context.Request.Path));
        };

        private static Exception Refused(PathString path)
        {
            var segments = path.Value!.Split('/');
            var refused = new PostgresException("refused", "ERROR", "ERROR", segments[^2]);
            return segments[^1] == "wrapped" ? new InvalidOperationException("wrapped", refused) : refused;
        }
    }

    private interface IServedHost : IDisposable
    {
        HttpClient CreateClient();
    }

    /// <summary>
    /// The host with its web server started and nothing else, configured as the shared hosts are
    /// (<see cref="MappedHosts.Configure"/>): no other hosted service runs, so the configuration Aspire would provide only
    /// has to be present, never reachable.
    /// </summary>
    private sealed class ServedHost<TEntryPoint>(string environment) : WebApplicationFactory<TEntryPoint>, IServedHost
        where TEntryPoint : class
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            MappedHosts.Configure(builder, environment);
            builder.ConfigureServices(services =>
            {
                foreach (var started in services.Where(IsStartedWork).ToList())
                {
                    services.Remove(started);
                }

                services.AddTransient<IStartupFilter, RefusedWriteProbe>();
            });
        }

        /// <summary>Every hosted service but the web server's own, which serves the requests.</summary>
        private static bool IsStartedWork(ServiceDescriptor descriptor) =>
            descriptor.ServiceType == typeof(IHostedService)
            && descriptor.ImplementationType?.FullName != "Microsoft.AspNetCore.Hosting.GenericWebHostService";
    }
}

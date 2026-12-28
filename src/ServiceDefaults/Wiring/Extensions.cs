using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Compliance.Classification;
using Microsoft.Extensions.Compliance.Redaction;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Instrumentation.AspNetCore;
using OpenTelemetry.Trace;
using SmartSolutionsLab.PharmaTraining.DataClassification;
using SmartSolutionsLab.PharmaTraining.ServiceDefaults.Telemetry;

namespace Microsoft.Extensions.Hosting;

/// <summary>Service discovery, resilience, health checks and OpenTelemetry for every service Aspire runs.</summary>
public static class Extensions
{
    private const string HealthEndpointPath = "/health";
    private const string AlivenessEndpointPath = "/alive";

    /// <summary>ASP.NET Core hosting's category; its request scope holds the request's path, which may carry a credential.</summary>
    private const string HostingDiagnostics = "Microsoft.AspNetCore.Hosting.Diagnostics";

    /// <summary>The name Microsoft.Extensions.AI's UseOpenTelemetry gives the model's traces and metrics by default.</summary>
    private const string ModelTelemetry = "Experimental.Microsoft.Extensions.AI";

    extension<TBuilder>(TBuilder builder)
        where TBuilder : IHostApplicationBuilder
    {
        public TBuilder AddServiceDefaults()
        {
            builder.ConfigureOpenTelemetry();
            builder.AddPersonalDataRedaction();
            builder.AddDefaultHealthChecks();
            builder.Services.TryAddSingleton(TimeProvider.System);
            // Which process each host is, for a run's log to tie a kill reported by pid to a service (#584).
            builder.Services.AddHostedService<ProcessStartedLog>();
            builder.Services.AddServiceDiscovery();
            builder.Services.ConfigureHttpClientDefaults(http =>
            {
                http.AddStandardResilienceHandler(IdempotentRetry.RetryIdempotentMethodsOnly);
                http.AddServiceDiscovery();
            });

            return builder;
        }

        public TBuilder ConfigureOpenTelemetry()
        {
            builder.Logging.AddOpenTelemetry(logging =>
            {
                logging.IncludeFormattedMessage = true;
                logging.IncludeScopes = true;
            });

            // A request's path may carry a credential (Certification's verification code, #311), and scopes are exported:
            // hosting's request scope, which holds the path, is never opened (it is opened only while its category logs), and
            // every request carries RequestLogScope instead, whose RequestPath is the route's template.
            builder.Logging.AddFilter(HostingDiagnostics, LogLevel.None);
            builder.Services.AddTransient<IStartupFilter, RequestLogScopeStartupFilter>();

            // A route marked RedactedRoute records its template as url.path, never the path it was called with; a request no
            // route took (no endpoint, or ASP.NET Core's 404 or 405, as for a HEAD to a marked route) records its first segment
            // alone, as its path may still carry the credential (#311). The edge sets EnrichWithHttpRequest; anything that adds
            // to either callback chains onto it rather than replacing it, or the redaction is lost.
            builder.Services.Configure<AspNetCoreTraceInstrumentationOptions>(options =>
                options.EnrichWithHttpResponse = (activity, response) =>
                {
                    var context = response.HttpContext;
                    var endpoint = context.GetEndpoint();
                    if (endpoint?.Metadata.GetMetadata<RedactedRoute>() is not null && RequestPaths.Template(context) is { } template)
                    {
                        activity.SetTag("url.path", template);
                    }
                    else if (endpoint is not RouteEndpoint || response.StatusCode is StatusCodes.Status404NotFound or StatusCodes.Status405MethodNotAllowed)
                    {
                        activity.SetTag("url.path", RequestPaths.FirstSegment(context.Request.Path.Value));
                    }
                });

            builder.Services.AddOpenTelemetry()
                .WithMetrics(metrics => metrics
                    .AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation()
                    .AddRuntimeInstrumentation()
                    .AddMeter(ModelTelemetry))
                .WithTracing(tracing => tracing
                    .AddSource(builder.Environment.ApplicationName)
                    .AddSource(ModelTelemetry)
                    .AddSource(
                        "SmartSolutionsLab.PharmaTraining.UseCases",
                        "Experimental.AGUI.Server")
                    .AddAspNetCoreInstrumentation(options =>
                        options.Filter = context =>
                            !context.Request.Path.StartsWithSegments(HealthEndpointPath)
                            && !context.Request.Path.StartsWithSegments(AlivenessEndpointPath))
                    .AddHttpClientInstrumentation());

            if (!string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
            {
                builder.Services.AddOpenTelemetry().UseOtlpExporter();
            }

            return builder;
        }

        /// <summary>
        /// Erases every value classified as personal data (<see cref="PersonalDataAttribute"/>) from every log entry, in
        /// every environment: a <c>[LoggerMessage]</c> parameter or a <c>[LogProperties]</c> member marked
        /// <c>[PersonalData]</c> is logged empty.
        /// </summary>
        public IHostApplicationBuilder AddPersonalDataRedaction()
        {
            builder.Logging.EnableRedaction();
            builder.Services.AddRedaction(ErasePersonalData);

            return builder;
        }

        public TBuilder AddDefaultHealthChecks()
        {
            builder.Services.AddHealthChecks()
                .AddCheck("self", () => HealthCheckResult.Healthy(), ["live"]);

            return builder;
        }
    }

    // A named method, not a lambda: code coverage, which instruments the host when the integration tests run it
    // in-process (testcontainers), rewrote the lambda into IL the runtime refused (InvalidProgramException).
    private static void ErasePersonalData(IRedactionBuilder redaction) =>
        redaction.SetRedactor<ErasingRedactor>(new DataClassificationSet(DataTaxonomy.PersonalData));

    extension(WebApplication app)
    {
        public WebApplication MapDefaultEndpoints()
        {
            Ensure.That(app).IsNotNull();

            // Health endpoints outside Development need a deliberate decision: https://aka.ms/aspire/healthchecks
            if (app.Environment.IsDevelopment())
            {
                // Probed without a token, by Aspire and by orchestrators, so anonymous where they are mapped.
                app.MapHealthChecks(HealthEndpointPath).AllowAnonymous();
                app.MapHealthChecks(
                    AlivenessEndpointPath,
                    new HealthCheckOptions { Predicate = check => check.Tags.Contains("live") }).AllowAnonymous();
            }

            return app;
        }
    }
}

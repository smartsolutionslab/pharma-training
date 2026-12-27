using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Persistence;
using SmartSolutionsLab.PharmaTraining.Contracts;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Api;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Infrastructure.Persistence;
using Wolverine;
using Wolverine.EntityFrameworkCore;

namespace SmartSolutionsLab.PharmaTraining.AdvisoryLocks.Tests;

/// <summary>
/// Learning as its service host registers it, on its migrated database. What it announces goes to a durable local queue
/// nothing handles, so it stays readable in Wolverine's storage; no broker, no hosted service of the module's.
/// </summary>
public static class LearningHost
{
    public static async Task<IHost> StartAsync<TAnnouncement>(
        string connectionString,
        IReadOnlyList<IInterceptor> interceptors,
        CancellationToken cancellationToken)
        where TAnnouncement : IntegrationEvent
    {
        var builder = Host.CreateApplicationBuilder();
        IEnumerable<KeyValuePair<string, string?>> initialData = [new("ConnectionStrings:database", connectionString)];
        builder.Configuration.AddInMemoryCollection(initialData);
        var learning = new LearningModule();
        learning.AddServices(builder.Services, builder.Configuration);
        builder.Services.RemoveAll<IHostedService>();
        builder.Services
            .AddDispatcher()
            .AddSingleton(TimeProvider.System)
            .AddSingleton<IPersonalMessagePurge>(_ => new PersonalMessagePurge(DatabaseDataSource.For(connectionString)))
            .ConfigureDbContext<LearningDbContext>(options => options.AddInterceptors(interceptors))
            .AddWolverine(options =>
            {
                options.ApplicationAssembly = typeof(LearningHost).Assembly;
                options.UseRuntimeCompilation();
                options.Discovery.DisableConventionalDiscovery();
                options.PersistModuleMessages(connectionString);
                options.UseEntityFrameworkCoreTransactions();
                options.PublishMessage<TAnnouncement>().ToLocalQueue("announced").UseDurableInbox();
            });
        builder.Services.AddEventStoresToMessaging([learning]);
        var host = builder.Build();
        await host.StartAsync(cancellationToken);
        return host;
    }
}

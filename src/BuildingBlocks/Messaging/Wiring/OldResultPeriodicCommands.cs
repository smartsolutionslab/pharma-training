using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using Microsoft.Extensions.Configuration;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// <see cref="PeriodicCommands"/> and <see cref="AnnouncementSweeps"/> for a command that still answers the old
/// <c>Result&lt;Unit, ApiError&gt;</c>, until every module has moved; #822 deletes this file. The compiler picks this
/// class or those by the command's constraint, so a registration stays as it is when its command moves.
/// </summary>
public static class OldResultPeriodicCommands
{
    extension(IServiceCollection services)
    {
        /// <summary><c>AddPeriodicCommand</c> for a command on the old result.</summary>
        public IServiceCollection AddPeriodicCommand<TCommand>(TimeSpan interval)
            where TCommand : ICommand<Result<Unit, ApiError>>, new() =>
            services.AddPeriodicCommandService<TCommand>(
                interval,
                static async (dispatcher, cancellationToken) =>
                    await dispatcher.SendAsync(new TCommand(), cancellationToken) switch
                    {
                        ApiError error => error,
                        Unit done => done,
                    });

        /// <summary><c>AddAnnouncementSweep</c> for a command on the old result.</summary>
        public IServiceCollection AddAnnouncementSweep<TCommand>(
            IConfiguration configuration,
            string module)
            where TCommand : ICommand<Result<Unit, ApiError>>, new()
        {
            Ensure.That(services).IsNotNull();

            var settings = AnnouncementSweepSettings.From(configuration, module);
            services.AddKeyedSingleton<AnnouncementSweepSettings>(typeof(TCommand), settings);
            return services.AddPeriodicCommand<TCommand>(settings.Interval);
        }
    }
}

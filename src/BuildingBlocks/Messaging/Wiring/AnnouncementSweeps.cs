using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using Microsoft.Extensions.Configuration;

namespace Microsoft.Extensions.DependencyInjection;

public static class AnnouncementSweeps
{
    extension(IServiceCollection services)
    {
        /// <summary>
        /// Runs the module's announcement sweep (#277, docs/adr/0016): <typeparamref name="TCommand"/>, sent every interval
        /// by a <see cref="PeriodicCommandService{TCommand}"/>, announces every stored event whose announcement never left.
        /// Reads <see cref="AnnouncementSweepSettings"/> from <c>&lt;module&gt;:AnnouncementSweep</c> once, so a bad value
        /// stops the host at startup, and registers them for the command's handler under the command's type, so each
        /// module's handler takes its own (<c>[FromKeyedServices(typeof(TCommand))]</c>) whichever modules share the
        /// container. The MigrationRunner never adds a module's services, so the sweep never runs there.
        /// </summary>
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

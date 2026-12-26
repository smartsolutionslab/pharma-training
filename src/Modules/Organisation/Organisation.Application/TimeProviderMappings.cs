using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;

internal static class TimeProviderMappings
{
    extension(TimeProvider time)
    {
        /// <summary>The clock's current instant.</summary>
        public Timestamp ToTimestamp() => Timestamp.From(time.GetUtcNow());
    }
}

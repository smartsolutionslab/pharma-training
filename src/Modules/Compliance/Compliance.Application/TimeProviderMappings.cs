using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application;

internal static class TimeProviderMappings
{
    extension(TimeProvider time)
    {
        /// <summary>The clock's current instant.</summary>
        public Timestamp ToTimestamp() => Timestamp.From(time.GetUtcNow());
    }
}

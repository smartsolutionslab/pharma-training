using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application;

internal static class TimeProviderMappings
{
    extension(TimeProvider time)
    {
        /// <summary>The clock's current instant.</summary>
        public Timestamp ToTimestamp() => Timestamp.From(time.GetUtcNow());
    }
}

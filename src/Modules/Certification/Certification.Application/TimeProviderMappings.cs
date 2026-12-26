using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Certificates;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Application;

internal static class TimeProviderMappings
{
    extension(TimeProvider time)
    {
        /// <summary>The clock's current instant.</summary>
        public Timestamp ToTimestamp() => Timestamp.From(time.GetUtcNow());
    }
}

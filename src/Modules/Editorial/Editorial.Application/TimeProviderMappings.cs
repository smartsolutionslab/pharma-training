using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;

internal static class TimeProviderMappings
{
    extension(TimeProvider time)
    {
        /// <summary>The clock's current instant.</summary>
        public Timestamp ToTimestamp() => Timestamp.From(time.GetUtcNow());
    }
}

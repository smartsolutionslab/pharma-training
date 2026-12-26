using SmartSolutionsLab.PharmaTraining.Contracts;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Consumers;

/// <summary>
/// When a received event counts as having happened (docs/adr/0023): when it was published, unless that lies after it was
/// received. A publisher's clock ahead of Compliance's would otherwise hold off every later lock or unlock.
/// </summary>
internal static class EventTimeMappings
{
    extension(IntegrationEvent message)
    {
        public Timestamp ToTimestampNoLaterThanNow(TimeProvider time)
        {
            Ensure.That(message).IsNotNull();
            Ensure.That(time).IsNotNull();

            var received = time.GetUtcNow();
            return Timestamp.From(message.Metadata.OccurredAt < received ? message.Metadata.OccurredAt : received);
        }
    }
}

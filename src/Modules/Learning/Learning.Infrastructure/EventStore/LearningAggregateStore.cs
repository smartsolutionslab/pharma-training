using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventStore;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Infrastructure.EventStore;

public sealed class LearningAggregateStore(ILearningEventStore store)
    : MartenAggregateStore<ILearningEventStore>(store), ILearningAggregateStore
{
    /// <summary>The module's event store lives in this schema, the one its DbContext uses.</summary>
    public const string Schema = "learning";

    /// <summary>The stored event types a sweep once read and none does any more; the MigrationRunner drops their index (docs/adr/0016).</summary>
    public static readonly IReadOnlyList<string> RetiredSweptEventTypes = ["content_completed", "session_started"];
}

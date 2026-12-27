using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventStore;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Infrastructure.EventStore;

public sealed class AssessmentAggregateStore(IAssessmentEventStore store)
    : MartenAggregateStore<IAssessmentEventStore>(store), IAssessmentAggregateStore
{
    /// <summary>The module's event store lives in this schema, the one its DbContext uses.</summary>
    public const string Schema = "assessment";

    /// <summary>The stored event types a sweep once read and none does any more; the MigrationRunner drops their index (docs/adr/0016).</summary>
    public static readonly IReadOnlyList<string> RetiredSweptEventTypes = ["attempt_submitted", "examination_passed", "examination_exhausted"];
}

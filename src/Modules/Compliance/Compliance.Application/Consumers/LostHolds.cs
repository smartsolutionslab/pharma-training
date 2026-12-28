using System.Diagnostics;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Consumers;

/// <summary>
/// What a consumer reads of a hold that lost its race (<see cref="IMemberStore.HoldMembershipsAsync"/>), to name it in
/// the exception that has the delivery tried again.
/// </summary>
internal static class LostHolds
{
    extension(LostRace race)
    {
        /// <summary>The SqlState PostgreSQL ended the hold with; a hold never answers a row version that moved on.</summary>
        internal string SqlState() => race switch
        {
            SaveDeadlocked deadlocked => deadlocked.SqlState,
            VersionMovedOn => throw new UnreachableException("A hold answered a row version that moved on."),
        };
    }
}

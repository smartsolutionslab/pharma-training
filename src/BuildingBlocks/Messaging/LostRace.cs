namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

/// <summary>
/// How a commit through a unit of work's <c>TryCommitAsync</c> (<see cref="RaceAnsweringUnitOfWork{TContext}"/>, or the
/// event store's) lost a race, having saved and sent nothing: an aggregate's row version or stream moved on since it was loaded, or PostgreSQL ended the save as a deadlock, a serialization failure or a
/// lock timeout. A module maps each to its own error with a switch without a discard arm, so a new case fails the build
/// until it is.
/// </summary>
public union LostRace(
    VersionMovedOn,
    SaveDeadlocked);

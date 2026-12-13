using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventSourcing;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Tests.Sessions;

/// <summary>An event the in-memory store appended (#679): the stream it is in, its version there, counted from 1, and the event.</summary>
internal sealed record AppendedEvent(
    Guid Stream,
    long StreamVersion,
    IDomainEvent Event);

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// The test classes that touch the editorial database's course versions, chapters, questions or answer options, or
/// count its deadlocks: they run one after the other, so no class's requests wait on another's gate or add to its
/// deadlock count. Membership follows who touches those tables, not who takes a gate: a gate that locks a whole table
/// (<see cref="EditorialDatabase.LockAnswerOptionsAsync"/>) holds every request that writes it, whichever test sent it,
/// and the republish's lock refuses every republish. A gate's count no longer takes such requests in (#561): it counts
/// the backends that wait for the gate's own rows or keys, or, at a table gate, those of the test's version, and those
/// behind them through rows and keys. The collection still keeps the deadlock count to one class at a time and keeps
/// other classes' requests from being held up by a gate. So every editorial test class that creates, reads or changes
/// a version, its chapters or its questions belongs in this collection, whether or not it takes a gate itself; a class
/// whose gate holds a request that has only read belongs in <see cref="EditorialTableGates"/> instead.
/// </summary>
[CollectionDefinition(Name)]
public sealed class EditorialDrafts
{
    public const string Name = "Editorial drafts";
}

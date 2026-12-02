namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// The test classes whose gate locks one of the editorial database's tables while the request it holds has only read
/// (#561 Q1): nothing in the database ties such a wait to the test's version, so their count takes in every backend on
/// the table (<see cref="EditorialDatabase.WaitUntilBlockedOnTableAsync"/>). They run alone, after every parallel
/// test, so no other class's request waits on the table at the same time; a load by Editorial's own consumers for
/// another version can still be counted. Running them alone rather than naming the load in production was the
/// developer's decision on #561 Q1 (B).
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class EditorialTableGates
{
    public const string Name = "Editorial table gates";
}

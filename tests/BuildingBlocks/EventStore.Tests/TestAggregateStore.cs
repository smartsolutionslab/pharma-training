using Marten;

namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventStore.Tests;

/// <summary>A module's store as the modules declare theirs: <see cref="MartenAggregateStore{TStore}"/> over a document store.</summary>
public sealed class TestAggregateStore(IDocumentStore store) : MartenAggregateStore<IDocumentStore>(store);

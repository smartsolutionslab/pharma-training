using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.DomainEvents;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Persistence;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// What a module's DbContext takes when a test builds one by hand to plant or read rows: the domain events of what it
/// saves go to no reaction. <see cref="ModuleDbContextDependencies.ForDesignTime"/> refuses such a save.
/// </summary>
public static class NoReactions
{
    private static readonly IServiceScopeFactory NoServices =
        new ServiceCollection().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();

    /// <summary>New for every context: a dispatch keeps the pending events of the one it belongs to.</summary>
    public static ModuleDbContextDependencies Dependencies() =>
        new(new DomainEventDispatch(NoServices, NullLogger<DomainEventDispatch>.Instance, []));
}

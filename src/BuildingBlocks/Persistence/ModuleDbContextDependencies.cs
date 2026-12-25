namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Persistence;

/// <summary>
/// What every module's DbContext takes beside its options: the services the project's choices give a context, each by
/// name. The container builds one per context, so a module's own DbContext has the same constructor whatever was chosen.
/// </summary>
public sealed record ModuleDbContextDependencies(SmartSolutionsLab.PharmaTraining.BuildingBlocks.DomainEvents.DomainEventDispatch DomainEvents)
{
    /// <summary>
    /// Stand-ins for a context built without the application, as <c>dotnet ef</c> builds one through a module's design-time
    /// factory: enough to build the model and write a migration, never to reach a request or a tenant.
    /// </summary>
    public static ModuleDbContextDependencies ForDesignTime() =>
        new(
            DomainEvents: SmartSolutionsLab.PharmaTraining.BuildingBlocks.DomainEvents.DomainEventDispatch.ForDesignTime());
}

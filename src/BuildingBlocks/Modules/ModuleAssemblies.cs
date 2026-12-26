using System.Reflection;

namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Modules;

public static class ModuleAssemblies
{
    /// <summary>The assembly of one layer (Domain, Application, Infrastructure, Api) of the module <typeparamref name="TModule"/> belongs to.</summary>
    public static Assembly Of<TModule>(string layer)
        where TModule : IModule =>
        Of(typeof(TModule), layer);

    public static Assembly Of(
        IModule module,
        string layer)
    {
        Ensure.That(module).IsNotNull();
        return Of(module.GetType(), layer);
    }

    /// <summary>The assembly of one layer of the module a type of any of its layers belongs to (ADR-0023).</summary>
    public static Assembly Of(
        Type module,
        string layer)
    {
        Ensure.That(module).IsNotNull();
        var api = module.Assembly.GetName().Name ?? throw new InvalidOperationException($"{module.Assembly} has no name.");
        return Assembly.Load(api[..api.LastIndexOf('.')] + "." + layer);
    }
}

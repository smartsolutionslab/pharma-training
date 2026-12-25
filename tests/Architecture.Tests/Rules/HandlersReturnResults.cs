using System.Reflection;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

public sealed class HandlersReturnResults : IArchitectureRule
{
    public string Description => "Every handler in an Application assembly returns a Result.";

    public IEnumerable<string> Violations(ArchitectureModel model)
    {
        Ensure.That(model).IsNotNull();

        var handlers = model.ModuleAssemblies
            .Where(assembly => assembly.GetName().Name!.EndsWith(".Application", StringComparison.Ordinal))
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type is { IsClass: true, IsAbstract: false } && type.Name.EndsWith(
                "Handler",
                StringComparison.Ordinal));

        foreach (var handler in handlers)
        {
            foreach (var method in handler.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(method => method.Name.StartsWith("Handle", StringComparison.Ordinal)))
            {
                if (!IsResult(method.ReturnType))
                {
                    yield return $"{handler.FullName}.{method.Name} returns {Unwrapped(method.ReturnType).Name}, not a Result<T>.";
                }
            }
        }
    }

    private static Type Unwrapped(Type type) =>
        type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Task<>) ? type.GetGenericArguments()[0] : type;

    // Result<T>, whose failure is an ApiError; the Domain's Result<T, TError> is mapped before a handler returns it. A
    // Result<T, ApiError> is code moved from typed-outcomes, which OldResultApiIsReplaced counts until fabric 0.14.0.
    private static bool IsResult(Type type)
    {
        type = Unwrapped(type);

        if (!type.IsGenericType) return false;

        return type.GetGenericTypeDefinition().FullName == "SmartSolutionsLab.PharmaTraining.Kernel.Result`1"
            || (type.GetGenericTypeDefinition() == typeof(Result<,>) && typeof(ApiError).IsAssignableFrom(type.GetGenericArguments()[1]));
    }
}

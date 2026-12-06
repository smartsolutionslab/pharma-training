using System.Reflection;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using Microsoft.Extensions.AI;

namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;

/// <summary>
/// The one way a use case becomes an agent's tool: the tool is the command or query, and a call sends it through
/// <see cref="IDispatcher"/>, exactly as an endpoint does. The architecture rule AgentToolsGoThroughTheDispatcher fails
/// a module that makes a tool any other way, and EveryAgentToolRequestIsValid one whose request <see cref="Problems"/>
/// refuses.
/// </summary>
public static class DispatcherTool
{
    private static readonly Type[] Requests = [typeof(ICommand<>), typeof(IQuery<>)];

    /// <summary>
    /// The command or query <typeparamref name="TRequest"/> as a tool named after it in snake case
    /// (<c>FindInvoice</c> becomes <c>find_invoice</c>), with the record as its input schema.
    /// </summary>
    /// <param name="dispatcher">Sends each call's request to its handler.</param>
    /// <param name="description">What the use case does, for the model: it reads this to decide when to call the tool.</param>
    public static AIFunction For<TRequest>(
        IDispatcher dispatcher,
        string description)
        where TRequest : class
    {
        Ensure.That(dispatcher).IsNotNull();
        Ensure.That(description).IsNotNullOrWhiteSpace();

        return new UseCaseFunction(typeof(TRequest), dispatcher, description);
    }

    /// <summary>
    /// What keeps a type from becoming a tool, empty when nothing does: the one definition <see cref="For"/> and the
    /// architecture rule share, so the build fails on what would fail when the agent is created.
    /// </summary>
    public static IReadOnlyList<string> Problems(Type request)
    {
        Ensure.That(request).IsNotNull();

        List<string> problems = [];
        if (request.IsAbstract || Contracts(request).Count != 1)
        {
            problems.Add($"{request.FullName} is not a command or a query; an agent's tool is a record that implements ICommand<T> or IQuery<T>.");
        }

        problems.AddRange(ActingPersons(request)
            .Where(property => !IsGuidValueObject(property.PropertyType))
            .Select(property => $"{request.FullName} has the acting person {property.Name} of type {property.PropertyType.Name}, which no caller's subject can become: an acting person is a value object over a Guid, IValueObject<Guid> with public static {property.PropertyType.Name} From(Guid value)."));
        problems.AddRange(OptionsInCollections(request, string.Empty, [])
            .Select(property => $"{request.FullName} has an Option inside a collection or dictionary at {property}: a tool's schema describes an absent value only as a property of its own (required, null when absent), so make it one or leave the Option out."));
        return problems;
    }

    /// <summary>
    /// Whether the property names the person the request acts for: it, or the constructor parameter of its name (a
    /// record's positional parameter), is marked <see cref="ActingPersonAttribute"/>.
    /// </summary>
    public static bool IsActingPerson(PropertyInfo property)
    {
        Ensure.That(property).IsNotNull();

        return property.IsDefined(typeof(ActingPersonAttribute), inherit: true)
            || (property.DeclaringType?.GetConstructors() ?? [])
                .SelectMany(constructor => constructor.GetParameters())
                .Any(parameter => string.Equals(
                    parameter.Name,
                    property.Name,
                    StringComparison.OrdinalIgnoreCase) && parameter.IsDefined(
                        typeof(ActingPersonAttribute),
                        inherit: true));
    }

    /// <summary>The request's own properties that name the person it acts for, which a tool binds from its caller.</summary>
    internal static IReadOnlyList<PropertyInfo> ActingPersons(Type request) =>
        [.. request.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(property => property.GetIndexParameters().Length == 0 && IsActingPerson(property))];

    /// <summary>A value object over a Guid that a caller's subject can become: a class with <c>public static T From(Guid value)</c>.</summary>
    public static bool IsGuidValueObject(Type type) =>
        type.IsClass
        && typeof(IValueObject<Guid>).IsAssignableFrom(type)
        && type.GetMethod(
            "From",
            BindingFlags.Public | BindingFlags.Static,
            [typeof(Guid)])?.ReturnType == type;

    /// <summary>The <c>ICommand&lt;T&gt;</c> or <c>IQuery&lt;T&gt;</c> the type implements.</summary>
    internal static IReadOnlyList<Type> Contracts(Type request) =>
        [.. request.GetInterfaces().Where(contract => contract.IsGenericType && Requests.Contains(contract.GetGenericTypeDefinition()))];

    /// <summary>The properties, by path (<c>Filter.Amounts</c>), whose type holds an Option as a collection's element or a dictionary's value.</summary>
    private static IEnumerable<string> OptionsInCollections(
        Type type,
        string path,
        HashSet<Type> seen)
    {
        if (!seen.Add(type))
        {
            yield break;
        }

        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(property => property.GetIndexParameters().Length == 0).OrderBy(property => property.MetadataToken))
        {
            var name = path.Length == 0 ? property.Name : $"{path}.{property.Name}";
            var propertyType = IsOption(property.PropertyType) ? property.PropertyType.GetGenericArguments()[0] : property.PropertyType;
            var parts = Parts(propertyType);
            if (parts.Length > 0 && parts.Any(HoldsOption))
            {
                yield return name;
                continue;
            }

            var described = parts.Length > 0 ? parts : [propertyType];
            foreach (var inner in described)
            {
                if (IsOwn(inner))
                {
                    foreach (var nested in OptionsInCollections(inner, name, seen))
                    {
                        yield return nested;
                    }
                }
            }
        }
    }

    /// <summary>
    /// A collection's elements, or a dictionary's keys and values, from the <c>IEnumerable&lt;T&gt;</c> the type implements,
    /// itself or by inheritance (<c>class Amounts : List&lt;Option&lt;int&gt;&gt;</c>); nothing for any other type.
    /// </summary>
    private static Type[] Parts(Type type)
    {
        if (type == typeof(string)) return [];

        var enumerables = (type.IsInterface ? type.GetInterfaces().Prepend(type) : type.GetInterfaces())
            .Where(contract => contract.IsGenericType && contract.GetGenericTypeDefinition() == typeof(IEnumerable<>))
            .Select(contract => contract.GetGenericArguments()[0]);
        return [.. enumerables
            .SelectMany(element => element.IsGenericType && element.GetGenericTypeDefinition() == typeof(KeyValuePair<,>) ? element.GetGenericArguments() : [element])
            .Distinct()];
    }

    /// <summary>
    /// Whether an Option is somewhere in the type: the type itself, a generic argument, or an element of a collection it
    /// is, by its own <c>IEnumerable&lt;T&gt;</c> or an inherited one (<c>List&lt;AmountCollection&gt;</c>), at any depth.
    /// </summary>
    private static bool HoldsOption(Type type) => HoldsOption(type, []);

    private static bool HoldsOption(
        Type type,
        HashSet<Type> seen) =>
        seen.Add(type)
        && (IsOption(type)
            || (type.IsGenericType && type.GetGenericArguments().Any(argument => HoldsOption(argument, seen)))
            || Parts(type).Any(element => HoldsOption(element, seen)));

    private static bool IsOption(Type type) => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Option<>);

    /// <summary>A type of the project's own, whose properties a tool's schema describes too.</summary>
    private static bool IsOwn(Type type) =>
        !type.IsPrimitive && !type.IsEnum && type != typeof(string) && type.Namespace?.StartsWith(
            "System",
            StringComparison.Ordinal) != true;
}

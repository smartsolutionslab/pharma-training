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
    /// The command <typeparamref name="TCommand"/> as a tool the model may call but the function-invoking client runs
    /// only once the user approved the call in the agent panel (docs/adr/0059): an <see cref="ApprovalRequiredAIFunction"/>
    /// named and described as <see cref="For"/> would make it. Even an approved call is sent only when the host confirmed
    /// that exact call, name and arguments, in this HTTP request (<see cref="ConfirmedToolCalls"/>), and only once.
    /// </summary>
    /// <param name="dispatcher">Sends each confirmed call's command to its handler.</param>
    /// <param name="description">What the command does, for the model: it reads this to decide when to call the tool.</param>
    public static AIFunction ForConfirmedCommand<TCommand>(
        IDispatcher dispatcher,
        string description)
        where TCommand : class
    {
        Ensure.That(dispatcher).IsNotNull();
        Ensure.That(description).IsNotNullOrWhiteSpace();

        var useCaseFunction = new UseCaseFunction(
            typeof(TCommand),
            dispatcher,
            description,
            confirmed: true);
        return new ApprovalRequiredAIFunction(useCaseFunction);
    }

    /// <summary>
    /// What keeps a type from becoming a tool, empty when nothing does: the one definition <see cref="For"/> and the
    /// architecture rule share, so the build fails on what would fail when the agent is created.
    /// </summary>
    public static IReadOnlyList<string> Problems(Type request) => RequestProblems(request, confirmed: false);

    /// <summary>
    /// What keeps a type from becoming a tool through <see cref="ForConfirmedCommand"/>, empty when nothing does: the
    /// checks of <see cref="Problems"/>, except that the request must be a command, since a query needs no confirmation.
    /// </summary>
    public static IReadOnlyList<string> ConfirmedCommandProblems(Type request) => RequestProblems(
        request,
        confirmed: true);

    /// <summary>
    /// Whether the property names the person the request acts for: it, or the constructor parameter of its name (a
    /// record's positional parameter), is marked <see cref="ActingPersonAttribute"/>.
    /// </summary>
    public static bool IsActingPerson(PropertyInfo property) => IsMarked<ActingPersonAttribute>(property);

    /// <summary>
    /// Whether the property, or a constructor parameter of its declaring type with its name (a record's positional parameter, the
    /// name compared ignoring case), carries <typeparamref name="TAttribute"/>.
    /// </summary>
    public static bool IsMarked<TAttribute>(PropertyInfo property)
        where TAttribute : Attribute
    {
        Ensure.That(property).IsNotNull();

        return property.IsDefined(typeof(TAttribute), inherit: true)
            || (property.DeclaringType?.GetConstructors() ?? [])
                .SelectMany(constructor => constructor.GetParameters())
                .Any(parameter => string.Equals(
                    parameter.Name,
                    property.Name,
                    StringComparison.OrdinalIgnoreCase) && parameter.IsDefined(
                        typeof(TAttribute),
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

    /// <summary>The problems of a request as <see cref="For"/> (a query) or <see cref="ForConfirmedCommand"/> (a command) would make it a tool.</summary>
    private static List<string> RequestProblems(
        Type request,
        bool confirmed)
    {
        Ensure.That(request).IsNotNull();

        List<string> problems = [];
        var contracts = Contracts(request);
        if (request.IsAbstract || contracts.Count != 1)
        {
            problems.Add($"{request.FullName} is not a command or a query; an agent's tool is a record that implements ICommand<T> or IQuery<T>.");
        }
        else if (!confirmed && contracts[0].GetGenericTypeDefinition() == typeof(ICommand<>))
        {
            problems.Add($"{request.FullName} is a command: a command is a tool only through DispatcherTool.ForConfirmedCommand, which the agent panel confirms first (docs/adr/0059).");
        }
        else if (confirmed && contracts[0].GetGenericTypeDefinition() == typeof(IQuery<>))
        {
            problems.Add($"{request.FullName} is a query: a query needs no confirmation; make it a tool with DispatcherTool.For.");
        }

        problems.AddRange(ActingPersons(request)
            .Where(property => property.PropertyType != typeof(Guid) && !IsGuidValueObject(property.PropertyType))
            .Select(property => $"{request.FullName} has the acting person {property.Name} of type {property.PropertyType.Name}, which no caller's subject can become: an acting person is a Guid or a value object over one, IValueObject<Guid> with public static {property.PropertyType.Name} From(Guid value)."));
        problems.AddRange(NestedActingPersons(request, string.Empty, [])
            .Select(path => $"{request.FullName} has the acting person {path} inside a value it holds, where the tool cannot write the caller's subject, so the model would choose it: an acting person is one of the request's own properties. Move it there, or mark it [ChosenPerson] if the caller may name someone else and the handler checks that."));
        problems.AddRange(OptionsInCollections(request, string.Empty, [])
            .Select(property => $"{request.FullName} has an Option inside a collection or dictionary at {property}: a tool's schema describes an absent value only as a property of its own (required, null when absent), so make it one or leave the Option out."));
        return problems;
    }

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
    /// The properties, by path (<c>Filter.ReadBy</c>), marked <see cref="ActingPersonAttribute"/> inside a value the
    /// request holds, through options, nullables, collections and dictionaries, at any depth; never the request's own.
    /// </summary>
    private static IEnumerable<string> NestedActingPersons(
        Type type,
        string path,
        HashSet<Type> seen)
    {
        // The request itself is not marked seen: another of it inside (Earlier) is walked once, its acting person nested.
        if (path.Length > 0 && !seen.Add(type))
        {
            yield break;
        }

        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(property => property.GetIndexParameters().Length == 0).OrderBy(property => property.MetadataToken))
        {
            var name = path.Length == 0 ? property.Name : $"{path}.{property.Name}";
            if (path.Length > 0 && IsActingPerson(property))
            {
                yield return name;
            }

            foreach (var inner in Within(property.PropertyType, []).Where(IsOwn))
            {
                foreach (var nested in NestedActingPersons(inner, name, seen))
                {
                    yield return nested;
                }
            }
        }
    }

    /// <summary>
    /// The types a value of the type holds, as a tool's schema describes them: an option's or a nullable's value, a
    /// collection's elements, a dictionary's keys and values, unwrapped at any depth; the type itself for anything else.
    /// </summary>
    private static IEnumerable<Type> Within(
        Type type,
        HashSet<Type> seen)
    {
        if (!seen.Add(type)) return [];

        if (IsOption(type)) return Within(type.GetGenericArguments()[0], seen);

        if (Nullable.GetUnderlyingType(type) is { } underlying) return Within(underlying, seen);

        var parts = Parts(type);
        return parts.Length == 0 ? [type] : parts.SelectMany(part => Within(part, seen));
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

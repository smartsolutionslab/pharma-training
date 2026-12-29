using System.Reflection;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

/// <summary>
/// Who acts in a request an agent's tool sends is the signed-in caller, never what the model (or text it read) says
/// (#628). The rule walks every member of a tool request, and of the project's own types it holds, at any depth, through
/// nullables, arrays, collections and dictionaries' values (each type once, so a request that
/// holds itself ends). A member is a person when its type, so unwrapped, has a name ending in <c>PersonId</c> or
/// <c>PersonIdentifier</c> (D12 names identity types <c>…Identifier</c>, #721), or when that type is a <see cref="Guid"/>
/// or a value object over one and the member's name, less one trailing <c>Identifiers</c>, <c>Identifier</c>, <c>Ids</c>
/// or <c>Id</c> and for a collection one trailing <c>s</c>, is or ends in one of <see cref="PersonNames"/>
/// (<c>Learner</c>, <c>OwnerIds</c>, <c>LearnerIdentifiers</c>, <c>ContactPerson</c>, <c>Members</c>). A request's own member named <c>By</c>, or ending in <c>By</c>
/// over an id, names who acts and is <see cref="ActingPersonAttribute"/>, whatever else it carries; any other person is
/// <see cref="ActingPersonAttribute"/> (a request's own member only: DispatcherTool refuses one nested deeper) or
/// <see cref="ChosenPersonAttribute"/>, on itself or on the record's parameter. A chosen person, at any depth, has a
/// reason that names the request's handler (the one type in the request's assembly implementing ICommandHandler or
/// IQueryHandler for it) and what it checks; the rule fails a blank reason, one that does not name that handler, and a
/// request with no handler, and every message about a chosen person quotes its reason (#639). Each message names the
/// member's path and type. The requests are found in the compiled code as EveryAgentToolRequestIsValid finds them.
/// </summary>
public sealed class ToolRequestsTakeTheActorFromTheCaller : IArchitectureRule
{
    private const string Actor = "By";

    /// <summary>The ends of a person type's name: today's <c>…PersonId</c> and D12's <c>…PersonIdentifier</c> (#721).</summary>
    private static readonly string[] PersonTypeEnds = ["PersonId", "PersonIdentifier"];

    /// <summary>The ends a member's name loses before it is read for a person, the longest first.</summary>
    private static readonly string[] IdentityEnds = ["Identifiers", "Identifier", "Ids", "Id"];

    /// <summary>
    /// The roles this domain gives a person, and the ends of a name that name one (<c>ContactPerson</c>, <c>ApprovedBy</c>,
    /// <c>RequestedFor</c>): a Guid member whose name, less a trailing Identifier(s) or Id(s) and a collection's plural s, is or ends in
    /// one of them is a person.
    /// </summary>
    private static readonly string[] PersonNames =
        ["Learner", "Person", "People", "Member", "Employee", "Owner", "Caller", "User", "Manager", "Editor", "Reviewer", "Approver", "Author", "Founder", "By", "For"];

    public string Description => "Every person a tool request holds, at any depth and through options, nullables and collections, is marked [ActingPerson] or [ChosenPerson(\"<Handler> checks …\")] with a reason naming the request's handler: a member whose type is named …PersonId or …PersonIdentifier, or a Guid or value object over one named (less Identifier, Identifiers, Id, Ids or a plural s) for a person: Learner, Person, People, Member, Employee, Owner, Caller, User, Manager, Editor, Reviewer, Approver, Author, Founder, or ending in one of them, …By or …For; and a request's own By, or …By over an id, is [ActingPerson], so the caller, not the model, is who acts.";

    public RuleScope Scope(ArchitectureModel model) => RuleScope.OfModules(model);

    public RuleProbe Probe => RuleProbe.Planting(
        "src/Modules/Planted/Planted.Application/PlantedAgent.cs",
        """
        using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;
        using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
        using Microsoft.Extensions.AI;

        namespace SmartSolutionsLab.PharmaTraining.Modules.Planted.Application;

        public static class PlantedAgent
        {
            public static AITool Tool(IDispatcher dispatcher) => DispatcherTool.For<PlantedQuery>(dispatcher, "planted");
        }
        """).With(
        "src/Modules/Planted/Planted.Application/PlantedQuery.cs",
        """
        using System;
        using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

        namespace SmartSolutionsLab.PharmaTraining.Modules.Planted.Application;

        public sealed record PlantedQuery(Guid Learner) : IQuery<string>;
        """);

    public IEnumerable<string> Violations(ArchitectureModel model)
    {
        Ensure.That(model).IsNotNull();

        return [.. EveryAgentToolRequestIsValid.AllToolRequests(model)
            .Select(tool => tool.Request)
            .Distinct()
            .SelectMany(request => Members(request, request.FullName!, [], own: true)
                .SelectMany(member => Violation(request, HandlerOf(request), member)))
            .Order(StringComparer.Ordinal)];
    }

    /// <summary>
    /// Every property of the type, by path from the request (<c>Request.Filter.Person</c>), then those of the project's own
    /// types it holds, each type once; a person's own type is not walked.
    /// </summary>
    internal static IEnumerable<(PropertyInfo Property, string Path, bool Own)> Members(
        Type type,
        string path,
        HashSet<Type> seen,
        bool own)
    {
        // The request itself is not marked seen: another of it inside (Earlier) is walked once, as a value it holds.
        if (!own && !seen.Add(type))
        {
            yield break;
        }

        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(property => property.GetIndexParameters().Length == 0))
        {
            var memberPath = $"{path}.{property.Name}";
            yield return (property, memberPath, own);

            foreach (var inner in Within(property.PropertyType).Where(inner => IsOwn(inner) && !IsId(inner) && !IsPersonType(inner)))
            {
                foreach (var nested in Members(inner, memberPath, seen, own: false))
                {
                    yield return nested;
                }
            }
        }
    }

    /// <summary>
    /// What is wrong with a member: it names who acts, it is a chosen person whose reason does not name the request's
    /// handler, or it is a person the request does not mark.
    /// </summary>
    private static IEnumerable<string> Violation(
        Type request,
        Type? handler,
        (PropertyInfo Property, string Path, bool Own) member)
    {
        var (property, path, own) = member;
        if (own && DispatcherTool.IsActingPerson(property))
        {
            yield break;
        }

        // Who acts is the caller's alone: [ChosenPerson] would leave it to the model, so it excuses no By.
        var shape = Shape(property.PropertyType);
        var chosen = ChosenPersonOf(property);
        var named = handler?.Name ?? "its handler";
        if (own && NamesWhoActs(property))
        {
            yield return $"{path} ({shape}) names who acts, but is not marked [ActingPerson]: over an agent's tool the model would choose it. Mark it [ActingPerson], so the tool takes it from the signed-in caller.";
        }
        else if (chosen is not null)
        {
            var problem = ChosenPersonProblem(request, path, chosen.Reason, handler);
            if (problem is not null)
            {
                yield return problem;
            }
        }
        else if (IsPerson(property))
        {
            yield return own
                ? $"{path} ({shape}) names a person the model would choose over an agent's tool. Mark it [ActingPerson] if the request acts for or reads the caller's own data (a \"my\" query; its type must then be a Guid or a value object over one, PersonId or PersonIdentifier), or [ChosenPerson(\"{named} checks …\")] if the caller may name someone else and {named} checks that."
                : $"{path} ({shape}) names a person inside a value the request holds, which the model would choose over an agent's tool. Mark it [ChosenPerson(\"{named} checks …\")] if the caller may name someone else and {named} checks that, or make the caller one of the request's own members, marked [ActingPerson].";
        }
    }

    /// <summary>
    /// By itself, or a name ending in By whose value is an id: a Guid or a value object over one (RequestedBy, ApprovedBy).
    /// A SortBy or GroupBy names no one and is the model's to choose.
    /// </summary>
    private static bool NamesWhoActs(PropertyInfo property) =>
        property.Name == Actor
        || (property.Name.EndsWith(Actor, StringComparison.Ordinal) && Within(property.PropertyType).Any(IsId));

    /// <summary>Its type, unwrapped, is named …PersonId or …PersonIdentifier; or it is a Guid, or a value object over one, under a name that names a person.</summary>
    private static bool IsPerson(PropertyInfo property) =>
        IsPersonType(property.PropertyType)
        || (Within(property.PropertyType).Any(IsId) && NamesAPerson(Stem(
            property.Name,
            IsCollection(property.PropertyType))));

    /// <summary>Is or ends in one of <see cref="PersonNames"/> (ordinal, case-sensitive).</summary>
    private static bool NamesAPerson(string stem) =>
        PersonNames.Any(end => stem.EndsWith(end, StringComparison.Ordinal));

    /// <summary>The name less one trailing Identifiers, Identifier, Ids or Id, and for a collection one trailing s.</summary>
    private static string Stem(
        string name,
        bool isCollection)
    {
        var end = IdentityEnds.FirstOrDefault(candidate => name.EndsWith(candidate, StringComparison.Ordinal));
        var stem = end is null ? name : name[..^end.Length];
        if (isCollection && stem.EndsWith('s'))
        {
            stem = stem[..^1];
        }

        return stem;
    }

    private static bool IsPersonType(Type type) =>
        Within(type).Any(inner => PersonTypeEnds.Any(end => inner.Name.EndsWith(end, StringComparison.Ordinal)));

    private static bool IsId(Type type) => type == typeof(Guid) || DispatcherTool.IsGuidValueObject(type);

    /// <summary>Whether the type, unwrapped from a nullable, is an array or a collection other than string.</summary>
    private static bool IsCollection(Type type)
    {
        if (Nullable.GetUnderlyingType(type) is { } underlying) return IsCollection(underlying);

        return type != typeof(string) && (type.IsInterface ? type.GetInterfaces().Prepend(type) : type.GetInterfaces())
            .Any(contract => contract.IsGenericType && contract.GetGenericTypeDefinition() == typeof(IEnumerable<>));
    }

    internal static IEnumerable<Type> Within(Type type) => Within(type, []);

    /// <summary>
    /// The types a value of the type holds: a nullable's value, an array's or a collection's elements, a
    /// dictionary's values, unwrapped at any depth; the type itself for anything else.
    /// </summary>
    private static IEnumerable<Type> Within(
        Type type,
        HashSet<Type> seen)
    {
        if (!seen.Add(type)) return [];

        if (Nullable.GetUnderlyingType(type) is { } underlying) return Within(underlying, seen);

        if (type == typeof(string)) return [type];

        var elements = (type.IsInterface ? type.GetInterfaces().Prepend(type) : type.GetInterfaces())
            .Where(contract => contract.IsGenericType && contract.GetGenericTypeDefinition() == typeof(IEnumerable<>))
            .Select(contract => contract.GetGenericArguments()[0])
            .Select(element => element.IsGenericType && element.GetGenericTypeDefinition() == typeof(KeyValuePair<,>) ? element.GetGenericArguments()[1] : element)
            .Distinct()
            .ToList();
        return elements.Count == 0 ? [type] : elements.SelectMany(element => Within(element, seen));
    }

    /// <summary>A type of the project's own, whose members the rule walks too.</summary>
    internal static bool IsOwn(Type type) =>
        !type.IsPrimitive && !type.IsEnum && type.Namespace?.StartsWith(
            "System",
            StringComparison.Ordinal) != true;

    /// <summary>The type as C# writes it, without namespaces: <c>IReadOnlyList&lt;PersonId&gt;</c>, <c>Guid?</c>.</summary>
    private static string Shape(Type type)
    {
        if (Nullable.GetUnderlyingType(type) is { } underlying) return $"{Shape(underlying)}?";

        if (type.IsArray) return $"{Shape(type.GetElementType()!)}[]";

        if (!type.IsGenericType) return type.Name;

        return $"{type.Name[..type.Name.IndexOf('`', StringComparison.Ordinal)]}<{string.Join(", ", type.GetGenericArguments().Select(Shape))}>";
    }

    /// <summary>What is wrong with a [ChosenPerson]'s reason, quoting it: blank, the request has no handler, or it does not name the handler.</summary>
    private static string? ChosenPersonProblem(
        Type request,
        string path,
        string? reason,
        Type? handler)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return $"{path} is [ChosenPerson] without a reason: say which handler checks what for the chosen person, [ChosenPerson(\"{handler?.Name ?? "<Handler>"} checks …\")].";
        }

        if (handler is null)
        {
            return $"{path} is [ChosenPerson(\"{reason}\")], but {request.Name} has no handler in its assembly to check it.";
        }

        if (!reason.Contains(handler.Name, StringComparison.Ordinal))
        {
            return $"{path} is [ChosenPerson(\"{reason}\")], which does not name {handler.Name}, the handler that checks it: say what {handler.Name} checks for the chosen person.";
        }

        return null;
    }

    /// <summary>The one type in the request's assembly implementing ICommandHandler or IQueryHandler for it, if any.</summary>
    private static Type? HandlerOf(Type request) =>
        request.Assembly.GetTypes()
            .Where(type => !type.IsAbstract && !type.IsInterface && type.GetInterfaces().Any(contract =>
                contract.IsGenericType
                && (contract.GetGenericTypeDefinition() == typeof(ICommandHandler<,>)
                    || contract.GetGenericTypeDefinition() == typeof(IQueryHandler<,>))
                && contract.GetGenericArguments()[0] == request))
            .OrderBy(type => type.FullName, StringComparer.Ordinal)
            .FirstOrDefault();

    /// <summary>
    /// The [ChosenPerson] on the property, or on a constructor parameter of its declaring type with its name (compared
    /// ignoring case, as <see cref="DispatcherTool.IsMarked{TAttribute}(PropertyInfo)"/> does), if either carries one.
    /// </summary>
    internal static ChosenPersonAttribute? ChosenPersonOf(PropertyInfo property) =>
        property.GetCustomAttribute<ChosenPersonAttribute>(inherit: true)
        ?? (property.DeclaringType?.GetConstructors() ?? [])
            .SelectMany(constructor => constructor.GetParameters())
            .Where(parameter => string.Equals(
                parameter.Name,
                property.Name,
                StringComparison.OrdinalIgnoreCase))
            .Select(parameter => parameter.GetCustomAttribute<ChosenPersonAttribute>(inherit: true))
            .FirstOrDefault(attribute => attribute is not null);
}

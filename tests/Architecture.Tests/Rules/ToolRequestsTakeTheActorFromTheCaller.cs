using System.Reflection;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

/// <summary>
/// Who acts in a request an agent's tool sends is the signed-in caller, never what the model (or text it read) says: a
/// property of a tool request named <c>By</c> or ending in <c>By</c> (<c>RequestedBy</c>, <c>ApprovedBy</c>) carries
/// <see cref="ActingPersonAttribute"/>, on itself or on the record's parameter, so the tool leaves it out of its schema and
/// sets it from the caller's subject (#628). The requests are found in the compiled code as EveryAgentToolRequestIsValid
/// finds them. A person the model may choose is <see cref="ChosenPersonAttribute"/> with a reason that names the request's
/// handler (the one type in the request's assembly implementing ICommandHandler or IQueryHandler for it) and what it
/// checks; the rule fails a blank reason, one that does not name that handler, and a request with no handler, and every
/// message about a chosen person quotes its reason (#639). A person is caught by its type (a value type, unwrapped from
/// Option and a collection, ending in PersonId) or by its name: a Guid or a Guid value object named for one of
/// <see cref="PersonNames"/> or ending in Person or Member (<c>Learner</c>, <c>OwnerIds</c>, <c>ContactPerson</c>),
/// whatever its type is called (#639).
/// </summary>
public sealed class ToolRequestsTakeTheActorFromTheCaller : IArchitectureRule
{
    private const string Actor = "By";

    public string Description => "Every property of an agent's tool request named By, or ending in By and holding an id, is marked [ActingPerson], and every person it holds (a person id, or a Guid or Guid value object named for a person: Learner, Person, People, Member, Employee, Owner, Caller, User, Manager, Editor, Approver, Author, Founder, …Person, …Member) is [ActingPerson] or [ChosenPerson(\"<Handler> checks …\")] with a reason naming the request's handler, so the caller, not the model, is who acts.";

    private const string PersonId = "PersonId";

    /// <summary>The roles this domain gives a person: a Guid member named for one of them (less a trailing Id or Ids, and a collection's plural s) is a person.</summary>
    private static readonly string[] PersonNames =
        ["Learner", "Person", "People", "Member", "Employee", "Owner", "Caller", "User", "Manager", "Editor", "Approver", "Author", "Founder"];

    /// <summary>A name ending in one of these, and longer than it (ContactPerson, PharmacyMember), is a person's too.</summary>
    private static readonly string[] PersonSuffixes = ["Person", "Member"];

    public IEnumerable<string> Violations(ArchitectureModel model)
    {
        Ensure.That(model).IsNotNull();

        return [.. EveryAgentToolRequestIsValid.AllToolRequests(model)
            .SelectMany(request => request.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(property => !DispatcherTool.IsActingPerson(property))
                .SelectMany(property => Violation(request, property)))
            .Order(StringComparer.Ordinal)];
    }

    /// <summary>
    /// By itself, or a name ending in By whose value is an id: a Guid or a value object over one (RequestedBy, ApprovedBy).
    /// A SortBy or GroupBy names no one and is the model's to choose.
    /// </summary>
    private static bool NamesWhoActs(PropertyInfo property) =>
        property.Name == Actor
        || (property.Name.EndsWith(Actor, StringComparison.Ordinal)
            && (property.PropertyType == typeof(Guid) || DispatcherTool.IsGuidValueObject(property.PropertyType)));

    /// <summary>What is wrong with a property that is not [ActingPerson]: it names who acts, it is a chosen person whose reason does not name its handler, or it is a person the request does not say the model may choose.</summary>
    private static IEnumerable<string> Violation(
        Type request,
        PropertyInfo property)
    {
        var handler = HandlerOf(request);
        var chosen = ChosenPersonOf(property);

        if (NamesWhoActs(property))
        {
            yield return $"{request.FullName}.{property.Name} names who acts, but is not marked [ActingPerson]: over an agent's tool the model would choose it. Mark it [ActingPerson], so the tool takes it from the signed-in caller.";
        }
        else if (chosen is not null)
        {
            var problem = ChosenPersonProblem(request, property, chosen.Reason, handler);
            if (problem is not null)
            {
                yield return problem;
            }
        }
        else if (NamesAPerson(property))
        {
            var named = handler?.Name ?? "its handler";
            yield return $"{request.FullName}.{property.Name} names a person ({TypeName(property.PropertyType)}) the model would choose over an agent's tool. Mark it [ActingPerson] if the request acts for or reads the caller's own data (a \"my\" query; its type must then be a value object over a Guid, PersonId), or [ChosenPerson(\"{named} checks …\")] if the caller may name someone else and {named} checks that.";
        }
    }

    /// <summary>
    /// Whether the property holds a person: its value type (unwrapped from Option, then from a collection) ends in
    /// PersonId, or is a Guid or a Guid value object and the property is named for a person.
    /// </summary>
    private static bool NamesAPerson(PropertyInfo property)
    {
        var value = Unwrapped(property.PropertyType, out var isCollection);
        if (value.Name.EndsWith(PersonId, StringComparison.Ordinal)) return true;

        return (value == typeof(Guid) || DispatcherTool.IsGuidValueObject(value))
            && IsPersonName(Stem(property.Name, isCollection));
    }

    /// <summary>The type a property's value is: unwrapped from Option&lt;T&gt;, then, for a collection other than string, its element type.</summary>
    private static Type Unwrapped(
        Type type,
        out bool isCollection)
    {
        var value = type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Option<>)
            ? type.GetGenericArguments()[0]
            : type;
        var element = ElementOf(value);
        isCollection = element is not null;
        return element ?? value;
    }

    /// <summary>The element type of an <c>IEnumerable&lt;E&gt;</c> other than string, if the type is one.</summary>
    private static Type? ElementOf(Type type)
    {
        if (type == typeof(string)) return null;

        if (type.IsArray) return type.GetElementType();

        return (type.IsInterface ? [type, .. type.GetInterfaces()] : type.GetInterfaces())
            .Where(contract => contract.IsGenericType && contract.GetGenericTypeDefinition() == typeof(IEnumerable<>))
            .Select(contract => contract.GetGenericArguments()[0])
            .FirstOrDefault();
    }

    /// <summary>The name less one trailing Ids or Id, and for a collection one trailing s.</summary>
    private static string Stem(
        string name,
        bool isCollection)
    {
        var stem = name.EndsWith("Ids", StringComparison.Ordinal) ? name[..^3]
            : name.EndsWith("Id", StringComparison.Ordinal) ? name[..^2]
            : name;
        if (isCollection && stem.EndsWith('s'))
        {
            stem = stem[..^1];
        }

        return stem;
    }

    /// <summary>One of <see cref="PersonNames"/>, or longer than and ending in Person or Member (ordinal, case-sensitive).</summary>
    private static bool IsPersonName(string stem) =>
        PersonNames.Contains(stem, StringComparer.Ordinal)
        || PersonSuffixes.Any(suffix => stem.Length > suffix.Length && stem.EndsWith(suffix, StringComparison.Ordinal));

    /// <summary>A type as code names it: <c>Option&lt;Guid&gt;</c>, <c>IReadOnlyList&lt;ProbeLearnerRef&gt;</c>.</summary>
    private static string TypeName(Type type) =>
        type.IsGenericType
            ? $"{type.Name[..type.Name.IndexOf('`', StringComparison.Ordinal)]}<{string.Join(", ", type.GetGenericArguments().Select(TypeName))}>"
            : type.Name;

    /// <summary>What is wrong with a [ChosenPerson]'s reason, quoting it: blank, the request has no handler, or it does not name the handler.</summary>
    private static string? ChosenPersonProblem(
        Type request,
        PropertyInfo property,
        string? reason,
        Type? handler)
    {
        var member = $"{request.FullName}.{property.Name}";
        if (string.IsNullOrWhiteSpace(reason))
        {
            return $"{member} is [ChosenPerson] without a reason: say which handler checks what for the chosen person, [ChosenPerson(\"{handler?.Name ?? "<Handler>"} checks …\")].";
        }

        if (handler is null)
        {
            return $"{member} is [ChosenPerson(\"{reason}\")], but {request.Name} has no handler in its assembly to check it.";
        }

        if (!reason.Contains(handler.Name, StringComparison.Ordinal))
        {
            return $"{member} is [ChosenPerson(\"{reason}\")], which does not name {handler.Name}, the handler that checks it: say what {handler.Name} checks for the chosen person.";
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

    /// <summary>The [ChosenPerson] on the property, or on the constructor parameter of its name, if either carries one.</summary>
    private static ChosenPersonAttribute? ChosenPersonOf(PropertyInfo property) =>
        property.GetCustomAttribute<ChosenPersonAttribute>(inherit: true)
        ?? (property.DeclaringType?.GetConstructors() ?? [])
            .SelectMany(constructor => constructor.GetParameters())
            .Where(parameter => parameter.Name == property.Name)
            .Select(parameter => parameter.GetCustomAttribute<ChosenPersonAttribute>(inherit: true))
            .FirstOrDefault(attribute => attribute is not null);
}

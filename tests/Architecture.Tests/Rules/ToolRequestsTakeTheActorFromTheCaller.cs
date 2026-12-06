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
/// message about a chosen person quotes its reason (#639).
/// </summary>
public sealed class ToolRequestsTakeTheActorFromTheCaller : IArchitectureRule
{
    private const string Actor = "By";

    public string Description => "Every property of an agent's tool request named By, or ending in By and holding an id, is marked [ActingPerson], and every person id it holds is [ActingPerson] or [ChosenPerson(\"<Handler> checks …\")] with a reason naming the request's handler, so the caller, not the model, is who acts.";

    private const string PersonId = "PersonId";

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
        else if (property.PropertyType.Name.EndsWith(PersonId, StringComparison.Ordinal))
        {
            var named = handler?.Name ?? "its handler";
            yield return $"{request.FullName}.{property.Name} is a person the model would choose over an agent's tool. Mark it [ActingPerson] if the request acts for or reads the caller's own data (a \"my\" query), or [ChosenPerson(\"{named} checks …\")] if the caller may name someone else and {named} checks that.";
        }
    }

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

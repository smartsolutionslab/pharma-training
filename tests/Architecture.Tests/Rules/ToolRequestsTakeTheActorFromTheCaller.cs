using System.Reflection;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

/// <summary>
/// Who acts in a request an agent's tool sends is the signed-in caller, never what the model (or text it read) says: a
/// property of a tool request named <c>By</c> or ending in <c>By</c> (<c>RequestedBy</c>, <c>ApprovedBy</c>) carries
/// <see cref="ActingPersonAttribute"/>, on itself or on the record's parameter, so the tool leaves it out of its schema and
/// sets it from the caller's subject (#628). The requests are found in the compiled code as EveryAgentToolRequestIsValid
/// finds them.
/// </summary>
public sealed class ToolRequestsTakeTheActorFromTheCaller : IArchitectureRule
{
    private const string Actor = "By";

    public string Description => "Every property of an agent's tool request named By, or ending in By and holding an id, is marked [ActingPerson], and every person id it holds is [ActingPerson] or [ChosenPerson], so the caller, not the model, is who acts.";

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

    /// <summary>What is wrong with a property that is not [ActingPerson]: it names who acts, or it is a person the request does not say the model may choose.</summary>
    private static IEnumerable<string> Violation(
        Type request,
        PropertyInfo property)
    {
        if (NamesWhoActs(property))
        {
            yield return $"{request.FullName}.{property.Name} names who acts, but is not marked [ActingPerson]: over an agent's tool the model would choose it. Mark it [ActingPerson], so the tool takes it from the signed-in caller.";
        }
        else if (property.PropertyType.Name.EndsWith(PersonId, StringComparison.Ordinal) && !IsChosenPerson(property))
        {
            yield return $"{request.FullName}.{property.Name} is a person the model would choose over an agent's tool. Mark it [ActingPerson] if the request acts for or reads the caller's own data (a \"my\" query), or [ChosenPerson] if the caller may name someone else and the handler checks that.";
        }
    }

    /// <summary>The property, or the constructor parameter of its name, carries [ChosenPerson].</summary>
    private static bool IsChosenPerson(PropertyInfo property) =>
        property.IsDefined(typeof(ChosenPersonAttribute), inherit: true)
        || (property.DeclaringType?.GetConstructors() ?? [])
            .SelectMany(constructor => constructor.GetParameters())
            .Any(parameter => parameter.Name == property.Name && parameter.IsDefined(
                typeof(ChosenPersonAttribute),
                inherit: true));
}

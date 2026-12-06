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

    public string Description => "Every property of an agent's tool request named By, or ending in By (RequestedBy, ApprovedBy) and holding a person's id, is marked [ActingPerson], so the caller, not the model, is who acts.";

    public IEnumerable<string> Violations(ArchitectureModel model)
    {
        Ensure.That(model).IsNotNull();

        return [.. EveryAgentToolRequestIsValid.AllToolRequests(model)
            .SelectMany(request => request.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(property => NamesWhoActs(property) && !DispatcherTool.IsActingPerson(property))
                .Select(property => $"{request.FullName}.{property.Name} names who acts, but is not marked [ActingPerson]: over an agent's tool the model would choose it. Mark it [ActingPerson], so the tool takes it from the signed-in caller."))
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
}

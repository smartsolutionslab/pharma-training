namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;

/// <summary>
/// Marks the member of a command or query that names the person it acts for (<c>PersonId By</c>). Over an agent's tool it
/// is bound from the caller, never from the model: the tool's schema leaves it out, and each call sets it from the
/// signed-in caller's subject (<c>sub</c>, else <see cref="System.Security.Claims.ClaimTypes.NameIdentifier"/>, a Guid
/// other than the empty one), whatever the model sent; without such a caller the call is refused and nothing is sent. Its
/// type is a value object over a Guid (<see cref="IValueObject{TValue}"/> with <c>public static T From(Guid value)</c>).
/// Put it on the positional parameter of a record or on the property. The architecture rule
/// ToolRequestsTakeTheActorFromTheCaller fails a tool request whose <c>By</c> member, or member ending in <c>By</c>, lacks it.
/// </summary>
[AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Property)]
public sealed class ActingPersonAttribute : Attribute;

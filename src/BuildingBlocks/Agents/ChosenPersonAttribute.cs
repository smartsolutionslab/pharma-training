namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;

/// <summary>
/// Marks a person a command or query names who is not the one it acts for, and whom the model may therefore choose over
/// an agent's tool: the learner a manager assigns a course to, say. The handler checks what the caller may do for that
/// person, as it does when an endpoint sends the request. A person the request acts for, or reads "my" data of, is
/// <see cref="ActingPersonAttribute"/> instead. The architecture rule ToolRequestsTakeTheActorFromTheCaller fails a tool
/// request whose person id carries neither.
/// </summary>
[AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Property)]
public sealed class ChosenPersonAttribute : Attribute;

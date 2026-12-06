namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;

/// <summary>
/// Marks a person a command or query names who is not the one it acts for, and whom the model may therefore choose over
/// an agent's tool: the learner a manager assigns a course to, say. The handler checks what the caller may do for that
/// person, as it does when an endpoint sends the request. A person the request acts for, or reads "my" data of, is
/// <see cref="ActingPersonAttribute"/> instead. The architecture rule ToolRequestsTakeTheActorFromTheCaller fails a tool
/// request holding a person that carries neither, at any depth of the request and of its own types, through options,
/// nullables, arrays, collections and dictionaries' values: a member whose type is named <c>…PersonId</c>, or a
/// <see cref="Guid"/> or value object over one whose name is or ends in Learner, Person, Member, Caller, Employee, Owner,
/// Manager, Editor, Reviewer, Approver, By or For.
/// </summary>
[AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Property)]
public sealed class ChosenPersonAttribute : Attribute;

namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;

/// <summary>
/// Marks a person a command or query names who is not the one it acts for, and whom the model may therefore choose over
/// an agent's tool: the learner a manager assigns a course to, say. The handler checks what the caller may do for that
/// person, as it does when an endpoint sends the request. A person the request acts for, or reads "my" data of, is
/// <see cref="ActingPersonAttribute"/> instead. The architecture rule ToolRequestsTakeTheActorFromTheCaller fails a tool
/// request holding a person that carries neither, at any depth of the request and of its own types, through options,
/// nullables, arrays, collections and dictionaries' values: a member whose type is named <c>…PersonId</c>, or a
/// <see cref="Guid"/> or value object over one whose name, less a trailing Id or Ids and a collection's plural s, is or
/// ends in Learner, Person, People, Member, Employee, Owner, Caller, User, Manager, Editor, Reviewer, Approver, Author,
/// Founder, By or For.
/// </summary>
/// <remarks>
/// The reason is required: it names the request's handler and what it checks for the chosen person
/// (<c>[ChosenPerson("AssignCourseHandler checks the caller manages the learner's pharmacy")]</c>).
/// ToolRequestsTakeTheActorFromTheCaller fails a blank reason or one that does not name the handler. The constructor
/// does not guard it: it runs when reflection reads the attribute, where a throw would crash the rule instead of naming
/// the member.
/// </remarks>
/// <param name="reason">Which handler checks what for the chosen person.</param>
[AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Property)]
public sealed class ChosenPersonAttribute(string reason) : Attribute
{
    /// <summary>Gets which handler checks what for the chosen person, as given.</summary>
    public string Reason { get; } = reason;
}

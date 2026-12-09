namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;

/// <summary>
/// What the current request knows about the agent run it serves, one per scope (#662, #616 D24). An agent's run
/// records here that the request runs it, with the pharmacy it selected, if any: the panel's run the pharmacy its
/// state selected (<c>TalkToTheAssistant</c>), and a question's run the pharmacy its body names
/// (<c>AskTheAssistant</c>, #684). A use case its tools send then stays within that pharmacy: <c>assign_course</c>,
/// <c>list_my_open_courses</c> and <c>list_team_overdue_courses</c> each check <see cref="Allows"/> in their handlers
/// before any module is asked (#684). A request that runs no agent (an endpoint) is not restricted by it. The state
/// and the body are untrusted, so they can only narrow what the run may do: a run that selected no pharmacy allows
/// none.
/// </summary>
public sealed class AssistantRun
{
    private bool inAgentRun;

    private Option<Guid> selectedPharmacy = Option<Guid>.None;

    /// <summary>
    /// Records that this request runs an agent, the panel's or a question's, with the pharmacy it selected. The empty
    /// Guid names no pharmacy, so a run started with it selects none.
    /// </summary>
    public void StartAgentRun(Option<Guid> pharmacy)
    {
        inAgentRun = true;
        selectedPharmacy = pharmacy.HasValue && pharmacy.Value != Guid.Empty ? pharmacy : Option<Guid>.None;
    }

    /// <summary>
    /// Whether a use case may act in the pharmacy: always outside an agent's run, and in one only for the pharmacy it
    /// selected.
    /// </summary>
    public bool Allows(Guid pharmacy) =>
        !inAgentRun || (selectedPharmacy.HasValue && selectedPharmacy.Value == pharmacy);
}

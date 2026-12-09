namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;

/// <summary>
/// What the current request knows about the agent run it serves, one per scope (#662, #616 D24). The panel's agent
/// records here that the request runs it, with the pharmacy the panel's state selected, if any; a use case its tools
/// send then stays within that pharmacy: <c>assign_course</c>, <c>list_my_open_courses</c> and
/// <c>list_team_overdue_courses</c> each check <see cref="Allows"/> in their handlers before any module is asked
/// (#684). A request that runs no panel agent (an endpoint) is not restricted by it. The state is untrusted, so it can
/// only narrow what the run may do: a run that selected no pharmacy allows none.
/// </summary>
public sealed class AssistantRun
{
    private bool inPanelRun;

    private Option<Guid> selectedPharmacy = Option<Guid>.None;

    /// <summary>Records that this request runs the panel's agent, with the pharmacy its state selected.</summary>
    public void StartPanelRun(Option<Guid> pharmacy)
    {
        inPanelRun = true;
        selectedPharmacy = pharmacy;
    }

    /// <summary>
    /// Whether a use case may act in the pharmacy: always outside a panel run, and in one only for the pharmacy it
    /// selected.
    /// </summary>
    public bool Allows(Guid pharmacy) =>
        !inPanelRun || (selectedPharmacy.HasValue && selectedPharmacy.Value == pharmacy);
}

using System.Text.Json.Serialization;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;

/// <summary>What an open course of the caller shows today; travels by name. Any other state breaks the contract.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<AssistantAssignmentState>))]
public enum AssistantAssignmentState
{
    Open,
    InProgress,
    Locked,
    Overdue,
}

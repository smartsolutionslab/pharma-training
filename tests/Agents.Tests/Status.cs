using System.Text.Json.Serialization;

namespace SmartSolutionsLab.PharmaTraining.Agents.Tests;

[JsonConverter(typeof(JsonStringEnumConverter<Status>))]
public enum Status
{
    Open,
    Closed,
}

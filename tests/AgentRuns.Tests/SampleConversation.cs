using System.Text.Json;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;
using Microsoft.Extensions.AI;

namespace SmartSolutionsLab.PharmaTraining.AgentRuns.Tests;

/// <summary>The query a module's agent would be run by.</summary>
public sealed record SampleConversation(
    IReadOnlyList<ChatMessage> Messages,
    JsonElement? State) : IAgentConversation;

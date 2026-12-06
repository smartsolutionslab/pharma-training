using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;

namespace SmartSolutionsLab.PharmaTraining.Agents.Tests;

/// <summary>A value a request holds whose reader is marked as the acting person, where no caller's subject is written.</summary>
public sealed record Reading([ActingPerson] Reader ReadBy);

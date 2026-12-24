using System.Text.Json;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// Assessment's <c>AttemptSubmitted</c> as it is stored, appended under its event type name (#307); what a planted one
/// takes over from a stored one unread is kept as JSON. Integration.Tests references no module (AGENTS.md: no per-module
/// ProjectReference in a shared file).
/// </summary>
internal sealed record PlantedAttemptSubmitted(
    Guid Examination,
    Guid Attempt,
    JsonElement Score,
    JsonElement Outcome,
    JsonElement FailedChapters,
    DateTimeOffset SubmittedAt);

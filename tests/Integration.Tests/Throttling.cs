namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>A service's log lines that name Service Bus throttling in this run (#590): how many, and when the first and last were seen.</summary>
public sealed record Throttling(
    int Lines,
    DateTimeOffset FirstSeenAt,
    DateTimeOffset LastSeenAt);

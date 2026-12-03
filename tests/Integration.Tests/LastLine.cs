namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>The last line a service logged in this run, and when the fixture saw it (#590).</summary>
public sealed record LastLine(
    string Content,
    DateTimeOffset SeenAt);

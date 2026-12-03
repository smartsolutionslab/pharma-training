namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>A service's receive log naming an envelope (#590): when the fixture first saw it, the last such line, and how many times it was logged.</summary>
public sealed record Receipt(
    DateTimeOffset SeenAt,
    string Line,
    int Times);

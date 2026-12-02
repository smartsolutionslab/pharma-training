namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>A service the fixture saw stop during the run (#543): its state then, its exit code when it had one, and when.</summary>
public sealed record ServiceStop(
    string Service,
    string State,
    int? ExitCode,
    DateTimeOffset At);

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// A service the fixture saw stop during the run (#543): its state then, its exit code when it had one, and when; since
/// #580 also the machine's memory at that moment, since a host ended by a signal logs nothing itself.
/// </summary>
public sealed record ServiceStop(
    string Service,
    string State,
    int? ExitCode,
    DateTimeOffset At,
    MemorySnapshot? Memory = null);

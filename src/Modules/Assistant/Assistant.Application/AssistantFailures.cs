namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;

/// <summary>Everything an assistant use case refuses, each with its own code.</summary>
public static class AssistantFailures
{
    public static ApiError NothingToCount() => new NothingToCount();

    public static ApiError NoCaller() => new NoCaller();

    public static ApiError InvalidQuestion() => new InvalidQuestion();

    public static ApiError ModuleRefused() => new ModuleRefused();

    public static ApiError ModuleNotFound() => new ModuleNotFound();

    public static ApiError ModuleRejected() => new ModuleRejected();

    public static ApiError ModuleLimitReached() => new ModuleLimitReached();

    public static ApiError ModuleUnavailable() => new ModuleUnavailable();
}

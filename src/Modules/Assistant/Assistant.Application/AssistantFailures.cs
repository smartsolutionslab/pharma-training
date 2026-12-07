namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;

/// <summary>Everything an assistant use case refuses, each with its own code.</summary>
public static class AssistantFailures
{
    public static ApiError NoCaller() => new NoCaller();

    public static ApiError InvalidQuestion() => new InvalidQuestion();

    public static ApiError NoAnswer() => new NoAnswer();

    public static ApiError AnswerLimitReached() => new AnswerLimitReached();

    public static ApiError ModuleRefused() => new ModuleRefused();

    public static ApiError ModuleNotFound() => new ModuleNotFound();

    public static ApiError ModuleRejected() => new ModuleRejected();

    public static ApiError ModuleLimitReached() => new ModuleLimitReached();

    public static ApiError ModuleUnavailable() => new ModuleUnavailable();

    public static ApiError InvalidAssignment() => new InvalidAssignment();

    public static ApiError LearnerNotFound() => new LearnerNotFound();

    public static ApiError LearnerAmbiguous() => new LearnerAmbiguous();

    public static ApiError CourseNotFound() => new CourseNotFound();

    public static ApiError CourseAmbiguous() => new CourseAmbiguous();

    public static ApiError TooManyRecords() => new TooManyRecords();

    public static ApiError NotTheSelectedPharmacy() => new NotTheSelectedPharmacy();
}

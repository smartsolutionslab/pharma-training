namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;

/// <summary>Everything the search of published course content refuses (#616 D8), each with its own code.</summary>
public static class CourseContentFailures
{
    public static ApiError InvalidSearchQuestion() => new InvalidSearchQuestion();

    public static ApiError InvalidSearchCount() => new InvalidSearchCount();
}

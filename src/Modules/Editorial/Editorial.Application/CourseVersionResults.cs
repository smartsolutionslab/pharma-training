using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;

/// <summary>
/// What a course version answered, as the use case's result, its refusal mapped by <see cref="CourseVersionFailures"/>.
/// Both cases are asked for, so a result nobody set throws here instead of passing for a success.
/// </summary>
public static class CourseVersionResults
{
    extension<TValue>(Result<TValue, DomainError> result)
        where TValue : notnull
    {
        public Result<TValue> WithApiErrors() => result switch
        {
            TValue value => value,
            DomainError refusal => CourseVersionFailures.From(refusal),
        };
    }

    extension<TValue>(Result<TValue, CourseVersionWorkflowError> result)
        where TValue : notnull
    {
        public Result<TValue> WithApiErrors() => result switch
        {
            TValue value => value,
            CourseVersionWorkflowError refusal => CourseVersionFailures.From(refusal),
        };
    }
}

using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Tests;

/// <summary>Asserts on the case a result holds. A default result holds none, so it passes neither as a success nor as a refusal.</summary>
internal static class ResultAssertions
{
    extension<TValue>(Result<TValue> result)
        where TValue : notnull
    {
        public TValue ShouldSucceed() => result.Value.ShouldBeOfType<TValue>();

        public ApiError ShouldBeRefused(string? customMessage = null) =>
            result.Value.ShouldNotBeNull(customMessage).ShouldBeAssignableTo<ApiError>(customMessage).ShouldNotBeNull();
    }

    extension<TValue>(Result<TValue, ExaminationError> result)
        where TValue : notnull
    {
        /// <summary>The refusal the examination answered with; null for a success, which no assertion on its type accepts.</summary>
        public object? Refusal => result is ExaminationError refusal ? refusal.Value : null;
    }
}

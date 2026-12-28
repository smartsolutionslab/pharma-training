namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Tests;

/// <summary>
/// The value or the error a result holds, failing the test when it holds the other or, as a default result does, neither.
/// </summary>
internal static class ResultAssertions
{
    extension<TValue>(Result<TValue> result)
        where TValue : notnull
    {
        public TValue ShouldSucceed(string? customMessage = null) =>
            result is TValue value ? value : throw Unexpected("a value", result, customMessage);

        public ApiError ShouldBeRefused(string? customMessage = null) =>
            result is ApiError error ? error : throw Unexpected("an error", result, customMessage);
    }

    private static ShouldAssertException Unexpected(
        string expected,
        object result,
        string? customMessage) => new($"the result should hold {expected} but was {result}. {customMessage}");
}

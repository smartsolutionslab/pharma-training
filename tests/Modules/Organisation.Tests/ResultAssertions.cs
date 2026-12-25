namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Tests;

/// <summary>
/// The value or the error a result holds, failing the test when it holds the other or, as a default result does, neither.
/// </summary>
public static class ResultAssertions
{
    extension<TValue>(Result<TValue> result)
        where TValue : notnull
    {
        public TValue ShouldSucceed() => result is TValue value ? value : throw Unexpected("a value", result);

        public ApiError ShouldBeRefused() => result is ApiError error ? error : throw Unexpected("an error", result);
    }

    extension<TValue, TError>(Result<TValue, TError> result)
        where TValue : notnull
        where TError : notnull
    {
        public TValue ShouldSucceed() => result is TValue value ? value : throw Unexpected("a value", result);

        public TError ShouldBeRefused() => result is TError error ? error : throw Unexpected("an error", result);
    }

    private static ShouldAssertException Unexpected(
        string expected,
        object result) => new($"the result should hold {expected} but was {result}");
}

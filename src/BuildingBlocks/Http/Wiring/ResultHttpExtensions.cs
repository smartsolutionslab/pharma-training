using Microsoft.AspNetCore.Http.HttpResults;

namespace Microsoft.AspNetCore.Http;

public static class ResultHttpExtensions
{
    /// <summary>The problem details extension holding the instant a refusal to retry later may be retried.</summary>
    public const string RetryAtExtension = "retryAt";

    /// <summary>
    /// The problem details extension holding the instant a refusal to retry later was refused at, on the clock
    /// <see cref="RetryAtExtension"/> was computed on; present only when the refusal carries it.
    /// </summary>
    public const string RefusedAtExtension = "refusedAt";

    extension<TValue, TError>(Result<TValue, TError> result)
        where TValue : notnull
        where TError : ApiError
    {
        /// <summary>200 with the value, or problem details carrying the error's status and code.</summary>
        /// <remarks>The typed union tells the OpenAPI document what a success returns, so clients are generated with its type.</remarks>
        public Results<Ok<TValue>, ProblemHttpResult> ToHttpResult() =>
            result.Match<Results<Ok<TValue>, ProblemHttpResult>>(
                value => TypedResults.Ok(value),
                error => ProblemOf(error));
    }

    extension<TError>(Result<Unit, TError> result)
        where TError : ApiError
    {
        /// <summary>204 without a body, or problem details carrying the error's status and code: for a change that answers nothing.</summary>
        public Results<NoContent, ProblemHttpResult> ToNoContentHttpResult() =>
            result.Match<Results<NoContent, ProblemHttpResult>>(
                _ => TypedResults.NoContent(),
                error => TypedResults.Problem(
                    title: error.Message,
                    statusCode: (int)error.Status,
                    extensions: new Dictionary<string, object?> { ["code"] = error.Code }));
    }

    extension<TValue, TError>(Result<TValue, TError> result)
        where TValue : notnull
        where TError : ApiError
    {
        /// <summary>201 with the value and its location, or problem details carrying the error's status and code: for a create.</summary>
        public Results<Created<TValue>, ProblemHttpResult> ToCreatedHttpResult(Func<TValue, string> location)
        {
            Ensure.That(location).IsNotNull();

            return result.Match<Results<Created<TValue>, ProblemHttpResult>>(
                value => TypedResults.Created(location(value), value),
                error => ProblemOf(error));
        }

        /// <summary>
        /// 201 with the value and its location when this call created it, 200 with the value when it found one already
        /// there, or problem details carrying the error's status and code: for a create that is idempotent.
        /// </summary>
        public Results<Created<TValue>, Ok<TValue>, ProblemHttpResult> ToCreatedOrOkHttpResult(
            bool created,
            Func<TValue, string> location)
        {
            Ensure.That(location).IsNotNull();

            return result.Match<Results<Created<TValue>, Ok<TValue>, ProblemHttpResult>>(
                value => created ? TypedResults.Created(location(value), value) : TypedResults.Ok(value),
                error => ProblemOf(error));
        }

        /// <summary>
        /// The value's bytes written straight into the response body by <paramref name="stream"/>, or problem details carrying
        /// the error's status and code: for a download the service assembles as it sends it.
        /// </summary>
        public Results<PushStreamHttpResult, ProblemHttpResult> ToStreamHttpResult(Func<TValue, PushStreamHttpResult> stream)
        {
            Ensure.That(stream).IsNotNull();

            return result.Match<Results<PushStreamHttpResult, ProblemHttpResult>>(
                value => stream(value),
                error => ProblemOf(error));
        }
    }

    /// <summary>
    /// Problem details carrying the error's status and code, and for a refusal to retry later
    /// (<see cref="RetryLaterFailure"/>) the instant as <c>retryAt</c>, from which the module's route group sets <c>Retry-After</c>,
    /// and, when the refusal carries it, the instant it was refused at as <c>refusedAt</c>, from which that wait is counted.
    /// </summary>
    private static ProblemHttpResult ProblemOf(ApiError error)
    {
        var extensions = new Dictionary<string, object?> { ["code"] = error.Code };
        if (error is RetryLaterFailure later)
        {
            extensions[RetryAtExtension] = later.RetryAt;
            if (later.RefusedAt.HasValue)
            {
                extensions[RefusedAtExtension] = later.RefusedAt.Value;
            }
        }

        return TypedResults.Problem(title: error.Message, statusCode: (int)error.Status, extensions: extensions);
    }
}

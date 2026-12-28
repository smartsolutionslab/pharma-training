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

    /// <remarks>The typed unions tell the OpenAPI document what a success returns, so clients are generated with its type.
    /// The error is matched first: a value type such as <c>object</c> would match an error too.</remarks>
    extension<TValue>(Result<TValue> result)
        where TValue : notnull
    {
        /// <summary>200 with the value, or the error's problem answer.</summary>
        public Results<Ok<TValue>, ProblemHttpResult> ToHttpResult() =>
            result switch
            {
                ApiError error => error.ToProblem(),
                TValue value => TypedResults.Ok(value),
            };

        /// <summary>200 with what <paramref name="answer"/> makes of the value, or the error's problem answer: a value object answers its raw value, which the OpenAPI document describes.</summary>
        public Results<Ok<TAnswer>, ProblemHttpResult> ToHttpResult<TAnswer>(Func<TValue, TAnswer> answer)
        {
            Ensure.That(answer).IsNotNull();

            return result switch
            {
                ApiError error => error.ToProblem(),
                TValue value => TypedResults.Ok(answer(value)),
            };
        }

        /// <summary>201 with the value and its location, or the error's problem answer: for a create.</summary>
        public Results<Created<TValue>, ProblemHttpResult> ToCreatedHttpResult(Func<TValue, string> location)
        {
            Ensure.That(location).IsNotNull();

            return result switch
            {
                ApiError error => error.ToProblem(),
                TValue value => TypedResults.Created(location(value), value),
            };
        }

        /// <summary>
        /// 201 with the value and its location when this call created it, 200 with the value when it found one already
        /// there, or the error's problem answer: for a create that is idempotent.
        /// </summary>
        public Results<Created<TValue>, Ok<TValue>, ProblemHttpResult> ToCreatedOrOkHttpResult(
            bool created,
            Func<TValue, string> location)
        {
            Ensure.That(location).IsNotNull();

            return result switch
            {
                ApiError error => error.ToProblem(),
                TValue value => created ? TypedResults.Created(location(value), value) : TypedResults.Ok(value),
            };
        }

        /// <summary>201 with what <paramref name="answer"/> makes of the value and its location, or the error's problem answer: for a create that answers a value object.</summary>
        public Results<Created<TAnswer>, ProblemHttpResult> ToCreatedHttpResult<TAnswer>(
            Func<TValue, TAnswer> answer,
            Func<TAnswer, string> location)
        {
            Ensure.That(answer).IsNotNull();
            Ensure.That(location).IsNotNull();

            return result switch
            {
                ApiError error => error.ToProblem(),
                TValue value => CreatedAt(location, answer(value)),
            };
        }
    }

    extension(Result<Unit> result)
    {
        /// <summary>204, or the error's problem answer: for a command that returns nothing.</summary>
        public Results<NoContent, ProblemHttpResult> ToNoContentHttpResult() =>
            result switch
            {
                Unit => TypedResults.NoContent(),
                ApiError error => error.ToProblem(),
            };
    }

    extension(ApiError error)
    {
        /// <summary>
        /// The problem details answer of an error: its status, its message as the title and its code, and for a refusal to
        /// retry later (<see cref="RetryLaterFailure"/>) the instant as <c>retryAt</c>, from which the module's route group
        /// sets <c>Retry-After</c>, and, when the refusal carries it, the instant it was refused at as <c>refusedAt</c>,
        /// from which that wait is counted.
        /// </summary>
        public ProblemHttpResult ToProblem()
        {
            var extensions = new Dictionary<string, object?> { ["code"] = error.Code };
            if (error is RetryLaterFailure later)
            {
                extensions[RetryAtExtension] = later.RetryAt;
                if (later.RefusedAt is { } refusedAt)
                {
                    extensions[RefusedAtExtension] = refusedAt;
                }
            }

            return TypedResults.Problem(title: error.Message, statusCode: (int)error.Status, extensions: extensions);
        }
    }

    private static Created<TAnswer> CreatedAt<TAnswer>(
        Func<TAnswer, string> location,
        TAnswer answer) => TypedResults.Created(location(answer), answer);
}

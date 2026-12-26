using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Http;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Microsoft.Extensions.DependencyInjection;

public static partial class ConcurrencyConflictResponses
{
    extension(IServiceCollection services)
    {
        /// <summary>
        /// A write PostgreSQL refused because a concurrent one won (40001, 40P01, 55P03) answers <c>409</c> problem details
        /// with the code of <see cref="ConcurrencyConflict"/>, wherever it was wrapped.
        /// </summary>
        public IServiceCollection AddConcurrencyConflictResponses() =>
            services.AddProblemDetails()
                .AddExceptionHandler<ConcurrencyConflictExceptionHandler>();
    }

    /// <summary>
    /// A serialization failure, a deadlock or a lock not available is the database refusing one of two concurrent writes,
    /// not a bug: the refused one changed nothing, and sending it again may succeed. Unlike <c>already-exists</c>.
    /// </summary>
    private sealed partial class ConcurrencyConflictExceptionHandler(
        IProblemDetailsService problemDetails,
        ILogger<ConcurrencyConflictExceptionHandler> logger)
        : ProblemExceptionHandler(problemDetails)
    {
        /// <summary>The code, title and status of every problem a lost concurrent write answers.</summary>
        private static readonly ConcurrencyConflict Refusal = new();

        protected override bool Recognises(Exception exception) => PostgresErrors.IsConcurrencyConflict(exception);

        /// <summary>Nothing from the exception reaches the caller: its message can name tables and quote values.</summary>
        protected override Problem Describe(Exception exception)
        {
            LogConflict(logger);
            return new Problem(
                (int)Refusal.Status,
                Refusal.Code,
                Refusal.Message,
                "Nothing was changed; sending the request again may succeed.");
        }

        [LoggerMessage(Level = LogLevel.Information, Message = "PostgreSQL refused a write that lost to a concurrent one; answered 409")]
        private static partial void LogConflict(ILogger logger);
    }
}

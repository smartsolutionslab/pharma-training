using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Http;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Microsoft.Extensions.DependencyInjection;

public static partial class UniqueConstraintResponses
{
    extension(IServiceCollection services)
    {
        /// <summary>
        /// A write a unique index refuses answers <c>409</c> problem details with the code
        /// of <see cref="AlreadyExists"/>; every other database failure stays a <c>500</c>.
        /// </summary>
        public IServiceCollection AddUniqueConstraintResponses() =>
            services.AddProblemDetails()
                .AddExceptionHandler<UniqueConstraintExceptionHandler>();
    }

    /// <summary>
    /// Matched on the database's error code anywhere among the inner exceptions, never on the exception type alone:
    /// <see cref="DbUpdateConcurrencyException"/> is a <see cref="DbUpdateException"/> too, and a lost update is not a
    /// duplicate key. EF Core wraps the provider's exception on SaveChanges; raw SQL throws it unwrapped. The use cases'
    /// entry reads it too, to log a use case that throws it at the level of the 409 it answers.
    /// </summary>
    internal static bool IsUniqueViolation(Exception exception) => PostgresErrors.IsUniqueViolation(exception);

    /// <summary>
    /// The backstop for a race past an application-level uniqueness check. The check stays the primary signal: it
    /// answers with an error that names the rule. Between the check and the insert another writer can take the key;
    /// the unique index then refuses the second insert, and this answers <c>409</c> instead of <c>500</c>.
    /// </summary>
    private sealed partial class UniqueConstraintExceptionHandler(
        IProblemDetailsService problemDetails,
        ILogger<UniqueConstraintExceptionHandler> logger) : ProblemExceptionHandler(problemDetails)
    {
        /// <summary>The code, title and status of every problem a unique-index violation answers.</summary>
        private static readonly AlreadyExists Refusal = new();

        protected override bool Recognises(Exception exception) => IsUniqueViolation(exception);

        /// <summary>Nothing from the exception reaches the caller: its message names the index and quotes the colliding values.</summary>
        protected override Problem Describe(Exception exception)
        {
            LogRefused(logger);
            return new Problem(
                (int)Refusal.Status,
                Refusal.Code,
                Refusal.Message,
                "Choose a different one; retrying this request unchanged is refused again.");
        }

        [LoggerMessage(Level = LogLevel.Information, Message = "A unique index refused the write; answered 409")]
        private static partial void LogRefused(ILogger logger);
    }
}

using System.Diagnostics;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;

namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

/// <summary>
/// The one entry and the one Activity every use case writes when it ends: a command or a query the dispatcher sends, an
/// integration event a consumer handles. The entry names the use case's kind and type, its outcome, the code and status
/// of a failure and how long it took, never a request's or an event's members. Its
/// level: a command and a consumer that succeed at Information, a query that succeeds at Debug; a failed result, and an
/// exception the host answers with a status, at that status's level (Warning for 401, 403 and 429, Information for any
/// other below 500, Error from 500), but in a consumer, which has no caller to answer, at Error; an exception the
/// caller's own cancellation caused at Information; every other exception at Error, with the exception attached. A
/// mapped or cancelled exception is not attached, since its message can quote the request or the event; its type is the
/// entry's error code. The Activity's status is Error exactly when the entry's level is.
/// </summary>
public static partial class UseCaseLog
{
    /// <summary>The ActivitySource every use case's Activity starts on; the service defaults trace it.</summary>
    public const string SourceName = "SmartSolutionsLab.PharmaTraining.UseCases";

    private const string SucceededOutcome = "Succeeded";
    private const string FailedOutcome = "Failed";
    private const string ThrewOutcome = "Threw";

    private static readonly ActivitySource Source = new(SourceName);

    /// <summary>
    /// Runs a command's or a query's handler and writes its entry and Activity. The handler's result is returned
    /// unchanged, and its exception is rethrown as itself, with its stack trace.
    /// </summary>
    public static async Task<TResult> RunAsync<TResult>(
        ILogger logger,
        TimeProvider time,
        UseCaseKind kind,
        Type request,
        Func<Task<TResult>> handle,
        CancellationToken cancellationToken)
    {
        Ensure.That(logger).IsNotNull();
        Ensure.That(time).IsNotNull();
        Ensure.That(request).IsNotNull();
        Ensure.That(handle).IsNotNull();

        var useCase = request.FullName ?? request.Name;
        using var activity = Start(kind, useCase, request.Name);
        var start = time.GetTimestamp();
        try
        {
            var result = await handle();
            var elapsed = time.GetElapsedTime(start);
            if (Failure<TResult>.Of(result) is { } failure)
            {
                Failed(logger, activity, kind, useCase, failure.Code, failure.Status, elapsed);
                return result;
            }

            Succeeded(logger, activity, kind, useCase, elapsed);
            return result;
        }
        catch (Exception exception)
        {
            Threw(logger, activity, kind, useCase, exception, time.GetElapsedTime(start), cancellationToken);
            throw;
        }
    }

    /// <summary>
    /// Runs one consumer's handler for one event and writes its entry and Activity; <paramref name="useCase"/> names
    /// the handler as <c>&lt;consumer's full name&gt;.&lt;method&gt;(&lt;event's name&gt;)</c>. Its exception is rethrown as
    /// itself, so whoever delivered the event still sees it fail.
    /// </summary>
    public static async Task RunConsumerAsync(
        ILogger logger,
        TimeProvider time,
        string useCase,
        string name,
        Func<Task> handle,
        CancellationToken cancellationToken)
    {
        Ensure.That(logger).IsNotNull();
        Ensure.That(time).IsNotNull();
        Ensure.That(handle).IsNotNull();

        using var activity = Start(UseCaseKind.Consumer, useCase, name);
        var start = time.GetTimestamp();
        try
        {
            await handle();
        }
        catch (Exception exception)
        {
            Threw(
                logger,
                activity,
                UseCaseKind.Consumer,
                useCase,
                exception,
                time.GetElapsedTime(start),
                cancellationToken);
            throw;
        }

        Succeeded(logger, activity, UseCaseKind.Consumer, useCase, time.GetElapsedTime(start));
    }

    /// <summary>
    /// Starts a use case's Activity, named <c>&lt;kind&gt; &lt;name&gt;</c>; null when nothing listens to
    /// <see cref="SourceName"/>. Whoever starts it writes the entry with <see cref="Succeeded"/> or <see cref="Threw"/>
    /// and then disposes it.
    /// </summary>
    public static Activity? Start(
        UseCaseKind kind,
        string useCase,
        string name)
    {
        var activity = Source.StartActivity($"{kind} {name}");
        activity?.SetTag("use_case.kind", kind.ToString());
        activity?.SetTag("use_case.type", useCase);
        return activity;
    }

    /// <summary>Writes the entry of a use case that succeeded.</summary>
    public static void Succeeded(
        ILogger logger,
        Activity? activity,
        UseCaseKind kind,
        string useCase,
        TimeSpan elapsed)
    {
        activity?.SetTag("use_case.outcome", SucceededOutcome);
        var level = kind == UseCaseKind.Query ? LogLevel.Debug : LogLevel.Information;
        LogSucceeded(logger, level, kind, useCase, SucceededOutcome, elapsed.TotalMilliseconds);
    }

    /// <summary>
    /// Writes the entry of a use case that threw: at Information when the caller cancelled it; with the status the host
    /// answers the exception with, at that status's level, or at Error for a consumer; or at Error with the exception
    /// attached.
    /// </summary>
    public static void Threw(
        ILogger logger,
        Activity? activity,
        UseCaseKind kind,
        string useCase,
        Exception exception,
        TimeSpan elapsed,
        CancellationToken cancellationToken)
    {
        Ensure.That(exception).IsNotNull();

        var code = exception.GetType().FullName;
        var cancelled = exception is OperationCanceledException && cancellationToken.IsCancellationRequested;
        var status = cancelled ? null : StatusOf(exception);
        var level = cancelled ? LogLevel.Information : LevelOf(kind == UseCaseKind.Consumer ? 500 : status ?? 500);
        End(activity, ThrewOutcome, code, level);
        if (status is not null)
        {
            LogFailed(logger, level, kind, useCase, ThrewOutcome, code, status, elapsed.TotalMilliseconds);
            return;
        }

        // A mapped exception's message can quote the request ("The duplicate key value is (...)", a guard's value),
        // so only an exception nothing answers, which the host logs with its message anyway, is attached.
        var attached = cancelled ? null : exception;
        LogThrew(logger, level, attached, kind, useCase, ThrewOutcome, code, elapsed.TotalMilliseconds);
    }

    private static void Failed(
        ILogger logger,
        Activity? activity,
        UseCaseKind kind,
        string useCase,
        string? code,
        int? status,
        TimeSpan elapsed)
    {
        var level = status is { } known ? LevelOf(known) : LogLevel.Information;
        End(activity, FailedOutcome, code, level);
        LogFailed(logger, level, kind, useCase, FailedOutcome, code, status, elapsed.TotalMilliseconds);
    }

    private static void End(
        Activity? activity,
        string outcome,
        string? code,
        LogLevel level)
    {
        activity?.SetTag("use_case.outcome", outcome);
        activity?.SetTag("error.type", code);
        if (level == LogLevel.Error)
        {
            activity?.SetStatus(ActivityStatusCode.Error);
        }
    }

    private static LogLevel LevelOf(int status) => status switch
    {
        401 or 403 or 429 => LogLevel.Warning,
        < 500 => LogLevel.Information,
        _ => LogLevel.Error,
    };

    /// <summary>
    /// The status the host answers an exception with when one of its exception handlers maps it; null for any other,
    /// which the host answers with 500.
    /// </summary>
    private static int? StatusOf(Exception exception) => exception switch
    {
        _ when Microsoft.Extensions.DependencyInjection.UniqueConstraintResponses.IsUniqueViolation(exception) => 409,
        _ when SmartSolutionsLab.PharmaTraining.BuildingBlocks.Persistence.PostgresErrors.IsConcurrencyConflict(exception) => 409,
        GuardException => 400,
        Microsoft.AspNetCore.Http.BadHttpRequestException badRequest => badRequest.StatusCode,
        _ when Microsoft.Extensions.DependencyInjection.DuplicateStreamResponses.IsDuplicateStream(exception) => 409,
        _ => null,
    };

    [LoggerMessage(Message = "{UseCaseKind} {UseCase} {Outcome} in {ElapsedMilliseconds} ms")]
    private static partial void LogSucceeded(
        ILogger logger,
        LogLevel level,
        UseCaseKind useCaseKind,
        string useCase,
        string outcome,
        double elapsedMilliseconds);

    [LoggerMessage(Message = "{UseCaseKind} {UseCase} {Outcome} with {ErrorCode} ({Status}) in {ElapsedMilliseconds} ms")]
    private static partial void LogFailed(
        ILogger logger,
        LogLevel level,
        UseCaseKind useCaseKind,
        string useCase,
        string outcome,
        string? errorCode,
        int? status,
        double elapsedMilliseconds);

    [LoggerMessage(Message = "{UseCaseKind} {UseCase} {Outcome} {ErrorCode} in {ElapsedMilliseconds} ms")]
    private static partial void LogThrew(
        ILogger logger,
        LogLevel level,
        Exception? exception,
        UseCaseKind useCaseKind,
        string useCase,
        string outcome,
        string? errorCode,
        double elapsedMilliseconds);

    /// <summary>
    /// Reads a handler's result: the code and status of a failure that is an <see cref="ApiError"/>, neither for another
    /// error, null for a success and for anything that is no result. A result nobody set holds neither case; the host
    /// answers it with 500, so it is a failure with that status and the code <c>unset-result</c>.
    /// </summary>
    private static class Failure<TResult>
    {
        private static readonly (string? Code, int? Status) NeverSet = ("unset-result", 500);
        private static readonly bool IsResult =
            typeof(TResult).IsGenericType && typeof(TResult).GetGenericTypeDefinition() == typeof(Result<>);

        public static (string? Code, int? Status)? Of(TResult result)
        {
            if (!IsResult || result is not IUnion union) return null;

            return union.Value switch
            {
                null => NeverSet,
                ApiError failure => (failure.Code, (int)failure.Status),
                _ => null,
            };
        }
    }
}

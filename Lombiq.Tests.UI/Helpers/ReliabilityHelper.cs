using Atata;
using OpenQA.Selenium;
using OpenQA.Selenium.Support.UI;
using System;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;

namespace Lombiq.Tests.UI.Helpers;

public static class ReliabilityHelper
{
    private static readonly Func<Func<Task<bool>>, Func<Task<bool>>> _retryIfStaleProcess = innerProcess => async () =>
    {
        try
        {
            // This needs to use await instead of returning the Task directly, because only this way can we catch the
            // exception below.
            return await innerProcess();
        }
        catch (WebDriverException ex) when (ex.IsStaleElementLikeException())
        {
            // When navigating away this exception will be thrown for all old element references. Not nice to use
            // exceptions but there doesn't seem to be a better way to do this.
            return false;
        }
    };

    private static readonly Func<Func<Task<bool>>, Func<Task<bool>>> _retryIfNotStaleProcess = innerProcess => async () =>
    {
        try
        {
            // This needs to use await instead of returning the Task directly, because only this way can we catch the
            // exception below.
            return await innerProcess();
        }
        catch (WebDriverException ex) when (ex.IsStaleElementLikeException())
        {
            return true;
        }
    };

    /// <summary>
    /// Executes the process repeatedly while it's not successful, with the given timeout and retry intervals. If the
    /// operation didn't succeed then throws a <see cref="TimeoutException"/>.
    /// </summary>
    /// <param name="process">
    /// The operation that potentially needs to be retried. Should return <see langword="true"/> if it's successful,
    /// <see langword="false"/> otherwise.
    /// </param>
    /// <param name="timeout">
    /// The maximum time allowed for the process to complete. Defaults to the default of <see
    /// cref="SafeWait{T}.Timeout"/>.
    /// </param>
    /// <param name="interval">
    /// The polling interval used by <see cref="SafeWait{T}"/>. Defaults to the default of <see
    /// cref="SafeWait{T}.PollingInterval"/>.
    /// </param>
    /// <param name="cancellationToken">The cancellation token to halt the operation early.</param>
    /// <exception cref="TimeoutException">
    /// Thrown if the operation didn't succeed even after retries within the allotted time.
    /// </exception>
    public static void DoWithRetriesOrFail(
        Func<bool> process,
        TimeSpan? timeout = null,
        TimeSpan? interval = null,
        Func<IWait<object>, string?>? getCustomMessage = null,
        CancellationToken cancellationToken = default) =>
        ThrowTimeoutExceptionIfNotSuccess(
            DoWithRetriesInternal(process, timeout, interval, cancellationToken),
            getCustomMessage);

    /// <summary>
    /// Executes the async process repeatedly while it's not successful, with the given timeout and retry intervals. If
    /// the operation didn't succeed then throws a <see cref="TimeoutException"/>.
    /// </summary>
    /// <param name="processAsync">
    /// The operation that potentially needs to be retried. Should return <see langword="true"/> if it's successful,
    /// <see langword="false"/> otherwise.
    /// </param>
    /// <param name="timeout">
    /// The maximum time allowed for the process to complete. Defaults to the default of <see
    /// cref="SafeWaitAsync{T}.Timeout"/>.
    /// </param>
    /// <param name="interval">
    /// The polling interval used by <see cref="SafeWaitAsync{T}"/>. Defaults to the default of <see
    /// cref="SafeWaitAsync{T}.PollingInterval"/>.
    /// </param>
    /// <param name="cancellationToken">The cancellation token to halt the operation early.</param>
    /// <exception cref="TimeoutException">
    /// Thrown if the operation didn't succeed even after retries within the allotted time.
    /// </exception>
    public static async Task DoWithRetriesOrFailAsync(
        Func<Task<bool>> processAsync,
        TimeSpan? timeout = null,
        TimeSpan? interval = null,
        Func<IWait<object>, string?>? getCustomMessage = null,
        CancellationToken cancellationToken = default) =>
        ThrowTimeoutExceptionIfNotSuccess(
            await DoWithRetriesInternalAsync(processAsync, timeout, interval, cancellationToken),
            getCustomMessage);

    /// <summary>
    /// Executes the process repeatedly while it's not successful, with the given timeout and retry intervals.
    /// </summary>
    /// <param name="processAsync">
    /// The operation that potentially needs to be retried. Should return <see langword="true"/> if it's successful,
    /// <see langword="false"/> otherwise.
    /// </param>
    /// <param name="timeout">
    /// The maximum time allowed for the process to complete. Defaults to the default of <see
    /// cref="SafeWaitAsync{T}.Timeout"/>.
    /// </param>
    /// <param name="interval">
    /// The polling interval used by <see cref="SafeWaitAsync{T}"/>. Defaults to the default of <see
    /// cref="SafeWaitAsync{T}.PollingInterval"/>.
    /// </param>
    /// <param name="cancellationToken">The cancellation token to halt the operation early.</param>
    /// <returns>
    /// <see langword="true"/> if <paramref name="processAsync"/> succeeded (regardless of it happening on the first try
    /// or during retries, <see langword="false"/> otherwise.
    /// </returns>
    public static async Task<bool> DoWithRetriesAsync(
        Func<Task<bool>> processAsync,
        TimeSpan? timeout = null,
        TimeSpan? interval = null,
        CancellationToken cancellationToken = default) =>
            (await DoWithRetriesInternalAsync(processAsync, timeout, interval, cancellationToken)).IsSuccess;

    /// <summary>
    /// Executes the process repeatedly while it's not successful, with the given timeout and retry intervals.
    /// Exceptions thrown by the process are caught and treated as failures.
    /// </summary>
    /// <param name="processAsync">
    /// The operation that potentially needs to be retried. Should return <see langword="true"/> if it's successful,
    /// <see langword="false"/> otherwise.
    /// </param>
    /// <param name="timeout">
    /// The maximum time allowed for the process to complete. Defaults to the default of <see
    /// cref="SafeWaitAsync{T}.Timeout"/>.
    /// </param>
    /// <param name="interval">
    /// The polling interval used by <see cref="SafeWaitAsync{T}"/>. Defaults to the default of <see
    /// cref="SafeWaitAsync{T}.PollingInterval"/>.
    /// </param>
    /// <param name="cancellationToken">The cancellation token to halt the operation early.</param>
    /// <returns>
    /// A tuple with a <see langword="bool"/> indicating if <paramref name="processAsync"/> succeeded (regardless of it
    /// happening on the first try or during retries, <see langword="false"/> otherwise. The second element is the
    /// <see cref="Exception"/> that was thrown by the process during the last attempt, if any.
    /// </returns>
    public static async Task<(bool IsSuccess, Exception? Exception)> DoWithRetriesAndCatchesAsync(
        Func<Task<bool>> processAsync,
        TimeSpan? timeout = null,
        TimeSpan? interval = null,
        CancellationToken cancellationToken = default)
    {
        Exception? exception = null;

        var isSuccess = (await DoWithRetriesInternalAsync(
                async () =>
                {
                    exception = null;

                    try
                    {
                        return await processAsync();
                    }
                    catch (Exception ex)
                    {
                        exception = ex;
                        return false;
                    }
                },
                timeout,
                interval,
                cancellationToken)).IsSuccess;

        return (isSuccess, exception);
    }

    /// <summary>
    /// Executes the process and retries if an element becomes stale (<see cref="StaleElementReferenceException"/>). If
    /// the operation didn't succeed then throws a <see cref="TimeoutException"/>.
    ///
    /// In situations like a DataTable load it is possible that the page will change during execution of multiple long
    /// running operations such as GetAll, causing stale virtual DOM. Such change tends to be near instantaneous and
    /// only happens once at a time so this should pass by the 2nd try.
    /// </summary>
    /// <param name="processAsync">
    /// The long running operation that may execute during DOM change and should be retried. Should return <see
    /// langword="true"/> if no retries are necessary, and throw <see cref="StaleElementReferenceException"/> or return
    /// <see langword="false"/> otherwise.
    /// </param>
    /// <param name="timeout">
    /// The maximum time allowed for the process to complete. Defaults to the default of <see
    /// cref="SafeWaitAsync{T}.Timeout"/>.
    /// </param>
    /// <param name="interval">
    /// The polling interval used by <see cref="SafeWaitAsync{T}"/>. Defaults to the default of <see
    /// cref="SafeWaitAsync{T}.PollingInterval"/>.
    /// </param>
    /// <param name="cancellationToken">The cancellation token to halt the operation early.</param>
    /// <exception cref="TimeoutException">
    /// Thrown if the operation didn't succeed even after retries within the allotted time.
    /// </exception>
    public static Task RetryIfStaleOrFailAsync(
        Func<Task<bool>> processAsync,
        TimeSpan? timeout = null,
        TimeSpan? interval = null,
        Func<IWait<object>, string?>? getCustomMessage = null,
        CancellationToken cancellationToken = default) =>
            DoWithRetriesOrFailAsync(_retryIfStaleProcess(processAsync), timeout, interval, getCustomMessage, cancellationToken);

    /// <summary>
    /// Executes the process and retries if an element becomes stale (<see cref="StaleElementReferenceException"/>).
    ///
    /// In situations like a DataTable load it is possible that the page will change during execution of multiple long
    /// running operations such as GetAll, causing stale virtual DOM. Such change tends to be near instantaneous and
    /// only happens once at a time so this should pass by the 2nd try.
    /// </summary>
    /// <param name="processAsync">
    /// The long running operation that may execute during DOM change and should be retried. Should return <see
    /// langword="true"/> if no retries are necessary, and throw <see cref="StaleElementReferenceException"/> or return
    /// <see langword="false"/> otherwise.
    /// </param>
    /// <param name="timeout">
    /// The maximum time allowed for the process to complete. Defaults to the default of <see
    /// cref="SafeWaitAsync{T}.Timeout"/>.
    /// </param>
    /// <param name="interval">
    /// The polling interval used by <see cref="SafeWaitAsync{T}"/>. Defaults to the default of <see
    /// cref="SafeWaitAsync{T}.PollingInterval"/>.
    /// </param>
    /// <param name="cancellationToken">The cancellation token to halt the operation early.</param>
    /// <returns>
    /// <see langword="true"/> if <paramref name="processAsync"/> succeeded (regardless of it happening on the first try
    /// or during retries, <see langword="false"/> otherwise.
    /// </returns>
    public static Task<bool> RetryIfStaleAsync(
        Func<Task<bool>> processAsync,
        TimeSpan? timeout = null,
        TimeSpan? interval = null,
        CancellationToken cancellationToken = default) =>
            DoWithRetriesAsync(_retryIfStaleProcess(processAsync), timeout, interval, cancellationToken);

    /// <summary>
    /// Executes the process and retries if no element is stale (<see cref="StaleElementReferenceException"/>).
    ///
    /// If the operation didn't succeed then throws a <see cref="TimeoutException"/>.
    /// </summary>
    /// <param name="processAsync">
    /// The long running operation that may execute during DOM change and should be retried. Should return <see
    /// langword="true"/> or throw <see cref="StaleElementReferenceException"/> if no retries are necessary, and return
    /// <see langword="false"/> otherwise.
    /// </param>
    /// <param name="timeout">
    /// The maximum time allowed for the process to complete. Defaults to the default of <see
    /// cref="SafeWaitAsync{T}.Timeout"/>.
    /// </param>
    /// <param name="interval">
    /// The polling interval used by <see cref="SafeWaitAsync{T}"/>. Defaults to the default of <see
    /// cref="SafeWaitAsync{T}.PollingInterval"/>.
    /// </param>
    /// <param name="cancellationToken">The cancellation token to halt the operation early.</param>
    /// <exception cref="TimeoutException">
    /// Thrown if the operation didn't succeed even after retries within the allotted time.
    /// </exception>
    public static Task RetryIfNotStaleOrFailAsync(
        Func<Task<bool>> processAsync,
        TimeSpan? timeout = null,
        TimeSpan? interval = null,
        Func<IWait<object>, string?>? getCustomMessage = null,
        CancellationToken cancellationToken = default) =>
            DoWithRetriesOrFailAsync(_retryIfNotStaleProcess(processAsync), timeout, interval, getCustomMessage, cancellationToken);

    /// <summary>
    /// Executes the process and retries if no element is stale (<see cref="StaleElementReferenceException"/>).
    /// </summary>
    /// <param name="processAsync">
    /// The long running operation that may execute during DOM change and should be retried. Should return <see
    /// langword="true"/> or throw <see cref="StaleElementReferenceException"/> if no retries are necessary, and return
    /// <see langword="false"/> otherwise.
    /// </param>
    /// <param name="timeout">
    /// The maximum time allowed for the process to complete. Defaults to the default of <see
    /// cref="SafeWaitAsync{T}.Timeout"/>.
    /// </param>
    /// <param name="interval">
    /// The polling interval used by <see cref="SafeWaitAsync{T}"/>. Defaults to the default of <see
    /// cref="SafeWaitAsync{T}.PollingInterval"/>.
    /// </param>
    /// <param name="cancellationToken">The cancellation token to halt the operation early.</param>
    /// <returns>
    /// <see langword="true"/> if <paramref name="processAsync"/> succeeded (regardless of it happening on the first try
    /// or during retries, <see langword="false"/> otherwise.
    /// </returns>
    public static Task<bool> RetryIfNotStaleAsync(
        Func<Task<bool>> processAsync,
        TimeSpan? timeout = null,
        TimeSpan? interval = null,
        CancellationToken cancellationToken = default) =>
            DoWithRetriesAsync(_retryIfNotStaleProcess(processAsync), timeout, interval, cancellationToken);

    /// <summary>
    /// Converts the provided callback into one that's only executed on the first call. This is usedful if you want to
    /// use the reliability helper to do something once and then wait for a state change.
    /// </summary>
    public static Func<Task> CreateSingleRunProcess(Func<Task> processAsync)
    {
        var first = true;

        return () =>
        {
            if (!first) return Task.CompletedTask;
            first = false;
            return processAsync();
        };
    }

    [StackTraceHidden]
    [SuppressMessage(
        "StyleCop.CSharp.ReadabilityRules",
        "SA1134:Attributes should not share line",
        Justification = "We use [StackTraceHidden] for lambdas to avoid polluting the stack trace.")]
    private static (bool IsSuccess, SafeWait<object> Wait) DoWithRetriesInternal(
        Func<bool> process,
        TimeSpan? timeout = null,
        TimeSpan? interval = null,
        CancellationToken cancellationToken = default)
    {
        var wait = new SafeWait<object>(new object());

        // If no values are supplied then the defaults specified in AtataFactory will be used.
        if (timeout != null) wait.Timeout = timeout.Value;
        if (interval != null) wait.PollingInterval = interval.Value;

        return (wait.Until(
            [StackTraceHidden] (_) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                return process();
            }),
            wait);
    }

    private static async Task<(bool IsSuccess, SafeWaitAsync<object> Wait)> DoWithRetriesInternalAsync(
        Func<Task<bool>> processAsync,
        TimeSpan? timeout = null,
        TimeSpan? interval = null,
        CancellationToken cancellationToken = default)
    {
        var wait = new SafeWaitAsync<object>(new object());

        // If no values are supplied then the defaults specified in AtataFactory will be used.
        if (timeout != null) wait.Timeout = timeout.Value;
        if (interval != null) wait.PollingInterval = interval.Value;

        return (await wait.UntilAsync(_ => processAsync(), cancellationToken), wait);
    }

    private static void ThrowTimeoutExceptionIfNotSuccess(
        (bool IsSuccess, IWait<object> Wait) retriesResult,
        Func<IWait<object>, string?>? getCustomMessage = null)
    {
        if (retriesResult.IsSuccess) return;

        var customMessage = getCustomMessage?.Invoke(retriesResult.Wait)?.Trim() is { Length: > 0 } customMessageResult
            ? $" Additional Information:\n{customMessageResult}"
            : string.Empty;

        throw new TimeoutException(
            $"The process didn't succeed with retries before timing out (timeout: {retriesResult.Wait.Timeout}, " +
            $"polling interval: {retriesResult.Wait.PollingInterval}).{customMessage}");
    }
}

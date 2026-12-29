using Atata;
using Lombiq.Tests.UI.Helpers;
using Lombiq.Tests.UI.Services;
using OpenQA.Selenium;
using OpenQA.Selenium.Support.UI;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Png;
using System;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Xunit;

namespace Lombiq.Tests.UI.Extensions;

public static class ReliabilityUITestContextExtensions
{
    /// <summary>
    /// Executes the process repeatedly while it's not successful, with the given timeout and retry intervals. If the
    /// operation didn't succeed then throws a <see cref="TimeoutException"/>.
    /// </summary>
    /// <param name="process">
    /// The operation that potentially needs to be retried. Should return <see langword="true"/> if it's successful,
    /// <see langword="false"/> otherwise.
    /// </param>
    /// <param name="timeout">
    /// The maximum time allowed for the process to complete. Defaults to <paramref
    /// name="context.Configuration.TimeoutConfiguration.RetryTimeout"/>.
    /// </param>
    /// <param name="interval">
    /// The polling interval used by <see cref="SafeWait{T}"/>. Defaults to <paramref
    /// name="context.Configuration.TimeoutConfiguration.RetryInterval"/>.
    /// </param>
    /// <exception cref="TimeoutException">
    /// Thrown if the operation didn't succeed even after retries within the allotted time.
    /// </exception>
    public static void DoWithRetriesOrFail(
        this UITestContext context,
        Func<bool> process,
        TimeSpan? timeout = null,
        TimeSpan? interval = null,
        Func<IWait<object>, string?>? getCustomMessage = null) =>
        ReliabilityHelper.DoWithRetriesOrFail(
            process,
            timeout ?? context.Configuration.TimeoutConfiguration.RetryTimeout,
            interval ?? context.Configuration.TimeoutConfiguration.RetryInterval,
            getCustomMessage,
            context.Configuration.TestCancellationToken);

    /// <summary>
    /// Executes the async process repeatedly until a navigation has occurred, with the given timeout and retry
    /// intervals. If the operation didn't succeed then throws a <see cref="TimeoutException"/>.
    /// </summary>
    /// <param name="processAsync">
    /// The operation that potentially needs to be retried.
    /// </param>
    /// <param name="timeout">
    /// The maximum time allowed for the process to complete. Defaults to <paramref
    /// name="context.Configuration.TimeoutConfiguration.RetryTimeout"/>.
    /// </param>
    /// <param name="interval">
    /// The polling interval used by <see cref="SafeWaitAsync{T}"/>. Defaults to <paramref
    /// name="context.Configuration.TimeoutConfiguration.RetryInterval"/>.
    /// </param>
    /// <exception cref="TimeoutException">
    /// Thrown if the operation didn't succeed even after retries within the allotted time.
    /// </exception>
    public static Task DoWithRetriesUntilNavigationHasOccurredOrFailAsync(
        this UITestContext context,
        Func<Task> processAsync,
        TimeSpan? timeout = null,
        TimeSpan? interval = null,
        Func<IWait<object>, string?>? getCustomMessage = null)
    {
        var navigationState = context.AsPageNavigationState();

        return context.DoWithRetriesOrFailAsync(
            async () =>
            {
                try
                {
                    await processAsync();
                }
                catch (WebDriverException ex) when (ex.IsStaleElementLikeException())
                {
                    context.Configuration.TestOutputHelper.WriteLineTimestampedAndDebug(
                        "Stale element exception with the message \"{0}\". This is normal if the process navigated away.",
                        ex.Message);
                }

                return navigationState.CheckIfNavigationHasOccurred();
            },
            timeout,
            interval,
            getCustomMessage);
    }

    /// <summary>
    /// Executes the async process repeatedly until the current URL changes occurred, with the given timeout and retry
    /// intervals. If the operation didn't succeed then throws a <see cref="TimeoutException"/>.
    /// </summary>
    /// <param name="processAsync">
    /// The operation that potentially needs to be retried.
    /// </param>
    /// <param name="timeout">
    /// The maximum time allowed for the process to complete. Defaults to <paramref
    /// name="context.Configuration.TimeoutConfiguration.RetryTimeout"/>.
    /// </param>
    /// <param name="interval">
    /// The polling interval used by <see cref="SafeWaitAsync{T}"/>. Defaults to <paramref
    /// name="context.Configuration.TimeoutConfiguration.RetryInterval"/>.
    /// </param>
    /// <exception cref="TimeoutException">
    /// Thrown if the operation didn't succeed even after retries within the allotted time.
    /// </exception>
    public static Task DoWithRetriesUntilUrlChangeOrFailAsync(
        this UITestContext context,
        Func<Task> processAsync,
        TimeSpan? timeout = null,
        TimeSpan? interval = null,
        Func<IWait<object>, string?>? getCustomMessage = null)
    {
        var originalUri = context.GetCurrentUri();

        return context.DoWithRetriesOrFailAsync(
            async () =>
            {
                try
                {
                    await processAsync();
                }
                catch (WebDriverException ex) when (ex.IsStaleElementLikeException())
                {
                    context.Configuration.TestOutputHelper.WriteLineTimestampedAndDebug(
                        "Stale element exception with the message \"{0}\". This is normal if the process navigated away to a different URL.",
                        ex.Message);
                }

                return context.GetCurrentUri() != originalUri;
            },
            timeout,
            interval,
            getCustomMessage);
    }

    /// <summary>
    /// Executes the async process repeatedly while it's not successful, with the given timeout and retry intervals. If
    /// the operation didn't succeed then throws a <see cref="TimeoutException"/>.
    /// </summary>
    /// <param name="processAsync">
    /// The operation that potentially needs to be retried. Should return <see langword="true"/> if it's successful,
    /// <see langword="false"/> otherwise.
    /// </param>
    /// <param name="timeout">
    /// The maximum time allowed for the process to complete. Defaults to <paramref
    /// name="context.Configuration.TimeoutConfiguration.RetryTimeout"/>.
    /// </param>
    /// <param name="interval">
    /// The polling interval used by <see cref="SafeWaitAsync{T}"/>. Defaults to <paramref
    /// name="context.Configuration.TimeoutConfiguration.RetryInterval"/>.
    /// </param>
    /// <exception cref="TimeoutException">
    /// Thrown if the operation didn't succeed even after retries within the allotted time.
    /// </exception>
    public static Task DoWithRetriesOrFailAsync(
        this UITestContext context,
        Func<Task<bool>> processAsync,
        TimeSpan? timeout = null,
        TimeSpan? interval = null,
        Func<IWait<object>, string?>? getCustomMessage = null) =>
        ReliabilityHelper.DoWithRetriesOrFailAsync(
            processAsync,
            timeout ?? context.Configuration.TimeoutConfiguration.RetryTimeout,
            interval ?? context.Configuration.TimeoutConfiguration.RetryInterval,
            getCustomMessage,
            context.Configuration.TestCancellationToken);

    /// <summary>
    /// Executes the async process and retries if an element becomes stale (throws <see
    /// cref="StaleElementReferenceException"/>). If the operation didn't succeed then throws a <see
    /// cref="TimeoutException"/>.
    ///
    /// In situations like a DataTable load it is possible that the page will change during execution of multiple long
    /// running operations such as <see cref="ElementRetrievalUITestContextExtensions.GetAll(UITestContext, By)"/>,
    /// causing stale virtual DOM. Such change tends to be near instantaneous and only happens once at a time so this
    /// should pass by the 2nd try.
    /// </summary>
    /// <param name="processAsync">
    /// The long running operation that may execute during DOM change and should be retried. Should return <see
    /// langword="true"/> if no retries are necessary, and throw <see cref="StaleElementReferenceException"/> or return
    /// <see langword="false"/> otherwise.
    /// </param>
    /// <param name="timeout">
    /// The maximum time allowed for the process to complete. Defaults to <paramref
    /// name="context.Configuration.TimeoutConfiguration.RetryTimeout"/>.
    /// </param>
    /// <param name="interval">
    /// The polling interval used by <see cref="SafeWaitAsync{T}"/>. Defaults to <paramref
    /// name="context.Configuration.TimeoutConfiguration.RetryInterval"/>.
    /// </param>
    /// <exception cref="TimeoutException">
    /// Thrown if the operation didn't succeed even after retries within the allotted time.
    /// </exception>
    public static Task RetryIfStaleOrFailAsync(
        this UITestContext context,
        Func<Task<bool>> processAsync,
        TimeSpan? timeout = null,
        TimeSpan? interval = null,
        Func<IWait<object>, string?>? getCustomMessage = null) =>
        ReliabilityHelper.RetryIfStaleOrFailAsync(
            processAsync,
            timeout ?? context.Configuration.TimeoutConfiguration.RetryTimeout,
            interval ?? context.Configuration.TimeoutConfiguration.RetryInterval,
            getCustomMessage,
            context.Configuration.TestCancellationToken);

    /// <summary>
    /// Executes the process and retries if no element is stale (throws <see
    /// cref="StaleElementReferenceException"/>).
    ///
    /// If the operation didn't succeed then throws a <see cref="TimeoutException"/>.
    /// </summary>
    /// <param name="processAsync">
    /// The long running operation that may execute during DOM change and should be retried. Should return <see
    /// langword="true"/> or throw <see cref="StaleElementReferenceException"/> if no retries are necessary, and return
    /// <see langword="false"/> otherwise.
    /// </param>
    /// <param name="timeout">
    /// The maximum time allowed for the process to complete. Defaults to <paramref
    /// name="context.Configuration.TimeoutConfiguration.RetryTimeout"/>.
    /// </param>
    /// <param name="interval">
    /// The polling interval used by <see cref="SafeWaitAsync{T}"/>. Defaults to <paramref
    /// name="context.Configuration.TimeoutConfiguration.RetryInterval"/>.
    /// </param>
    /// <exception cref="TimeoutException">
    /// Thrown if the operation didn't succeed even after retries within the allotted time.
    /// </exception>
    public static Task RetryIfNotStaleOrFailAsync(
        this UITestContext context,
        Func<Task<bool>> processAsync,
        TimeSpan? timeout = null,
        TimeSpan? interval = null,
        Func<IWait<object>, string?>? getCustomMessage = null) =>
        ReliabilityHelper.RetryIfNotStaleOrFailAsync(
            processAsync,
            timeout ?? context.Configuration.TimeoutConfiguration.RetryTimeout,
            interval ?? context.Configuration.TimeoutConfiguration.RetryInterval,
            getCustomMessage,
            context.Configuration.TestCancellationToken);

    /// <summary>
    /// Retrieves the value returned by <paramref name="process"/> and retries if an element becomes stale (throws <see
    /// cref="StaleElementReferenceException"/>). If the operation didn't succeed then throws a <see
    /// cref="TimeoutException"/>.
    /// </summary>
    /// <param name="process">
    /// The long running operation that may execute during DOM change and should be retried. Should return a value if no
    /// retries are necessary, and throw <see cref="StaleElementReferenceException"/> otherwise.
    /// </param>
    /// <param name="timeout">
    /// The maximum time allowed for the process to complete. Defaults to <paramref
    /// name="context.Configuration.TimeoutConfiguration.RetryTimeout"/>.
    /// </param>
    /// <param name="interval">
    /// The polling interval used by <see cref="SafeWaitAsync{T}"/>. Defaults to <paramref
    /// name="context.Configuration.TimeoutConfiguration.RetryInterval"/>.
    /// </param>
    /// <exception cref="TimeoutException">
    /// Thrown if the operation didn't succeed even after retries within the allotted time.
    /// </exception>
    [SuppressMessage(
        "StyleCop.CSharp.ReadabilityRules",
        "SA1134:Attributes should not share line",
        Justification = "We use [StackTraceHidden] for lambdas to avoid polluting the stack trace.")]
    public static T RetrieveWithRetriesIfStaleOrFail<T>(
        this UITestContext context,
        Func<T> process,
        TimeSpan? timeout = null,
        TimeSpan? interval = null,
        Func<IWait<object>, string?>? getCustomMessage = null)
    {
        // The default value is only needed to satisfy the compiler, it's always overwritten by DoWithRetriesOrFail by
        // the time the method returns.
        T? result = default;

        context.DoWithRetriesOrFail(
            [StackTraceHidden] () =>
            {
                try
                {
                    result = process();
                }
                catch (WebDriverException ex) when (ex.IsStaleElementLikeException())
                {
                    return false;
                }

                return true;
            },
            timeout,
            interval,
            getCustomMessage);

        return result!;
    }

    /// <summary>
    /// Executes the process and retries if an element becomes stale (throws <see
    /// cref="StaleElementReferenceException"/>). If the operation didn't succeed then throws a <see
    /// cref="TimeoutException"/>.
    /// </summary>
    /// <param name="process">
    /// The long running operation that may execute during DOM change and should be retried. Should return complete if
    /// no retries are necessary, and throw <see cref="StaleElementReferenceException"/> otherwise.
    /// </param>
    /// <param name="timeout">
    /// The maximum time allowed for the process to complete. Defaults to <paramref
    /// name="context.Configuration.TimeoutConfiguration.RetryTimeout"/>.
    /// </param>
    /// <param name="interval">
    /// The polling interval used by <see cref="SafeWaitAsync{T}"/>. Defaults to <paramref
    /// name="context.Configuration.TimeoutConfiguration.RetryInterval"/>.
    /// </param>
    /// <exception cref="TimeoutException">
    /// Thrown if the operation didn't succeed even after retries within the allotted time.
    /// </exception>
    public static void DoWithRetriesIfStaleOrFail(
        this UITestContext context,
        Action process,
        TimeSpan? timeout = null,
        TimeSpan? interval = null,
        Func<IWait<object>, string?>? getCustomMessage = null) =>
        context.DoWithRetriesOrFail(
            () =>
            {
                try
                {
                    process();
                }
                catch (WebDriverException ex) when (ex.IsStaleElementLikeException())
                {
                    return false;
                }

                return true;
            },
            timeout,
            interval,
            getCustomMessage);

    /// <summary>
    /// Tries to execute an operation until the given element exists.
    /// </summary>
    /// <param name="processAsync">Operation to execute.</param>
    /// <param name="elementToWaitFor">Selector of the element that's required to exist.</param>
    /// <param name="timeout">Timeout of the operation.</param>
    /// <param name="interval">Time between retries.</param>
    /// <param name="existsTimeout">Timeout of checking the existence of the given element.</param>
    public static Task DoWithRetriesUntilExistsAsync(
        this UITestContext context,
        Func<Task> processAsync,
        By elementToWaitFor,
        TimeSpan? timeout = null,
        TimeSpan? interval = null,
        TimeSpan? existsTimeout = null,
        Func<IWait<object>, string?>? getCustomMessage = null) =>
        context.DoWithRetriesOrFailAsync(
            async () =>
            {
                await processAsync();

                existsTimeout ??= GetExistsTimeout(context, timeout);

                return ExistsWithin(context, elementToWaitFor, existsTimeout.Value, interval);
            },
            timeout,
            interval,
            getCustomMessage ?? (_ => $"The process failed to cause the element \"{elementToWaitFor}\" to exist."));

    /// <summary>
    /// Tries to execute an operation until the given element goes missing.
    /// </summary>
    /// <param name="processAsync">Operation to execute.</param>
    /// <param name="elementToWaitForGoMissing">Selector of the element that's required to go missing.</param>
    /// <param name="timeout">Timeout of the operation.</param>
    /// <param name="interval">Time between retries.</param>
    /// <param name="existsTimeout">Timeout of checking the existence of the given element.</param>
    public static Task DoWithRetriesUntilMissingAsync(
        this UITestContext context,
        Func<Task> processAsync,
        By elementToWaitForGoMissing,
        TimeSpan? timeout = null,
        TimeSpan? interval = null,
        TimeSpan? existsTimeout = null,
        Func<IWait<object>, string?>? getCustomMessage = null) =>
        context.DoWithRetriesOrFailAsync(
            async () =>
            {
                await processAsync();

                existsTimeout ??= GetExistsTimeout(context, timeout);

                return MissingWithin(context, elementToWaitForGoMissing, existsTimeout.Value, interval);
            },
            timeout,
            interval,
            getCustomMessage ?? (_ => $"The process failed to cause the element \"{elementToWaitForGoMissing}\" to go missing."));

    /// <summary>
    /// Waits until the element to be ready, to avoid animation related issues.
    /// </summary>
    /// <param name="elementToWait">Selector of the element that's required to be ready.</param>
    /// <param name="timeout">Timeout of the operation.</param>
    /// <param name="interval">Time between retries.</param>
    /// <returns>Hash calculated from captured screen shot of element region.</returns>
    public static string? WaitElementToNotChange(
        this UITestContext context,
        By elementToWait,
        TimeSpan? timeout = null,
        TimeSpan? interval = null)
    {
        string? lastHash = null;
        context.DoWithRetriesOrFail(
            () =>
            {
                var element = context.GetMaybe(elementToWait);
                var hash = context.ComputeElementImageHash(element);

                var ready = hash == lastHash;

                lastHash = hash;

                return ready;
            },
            timeout,
            interval,
            _ => $"Element {elementToWait} didn't stop changing within the time limit.");

        return lastHash;
    }

    /// <summary>
    /// Waits until the scrolling to be ready.
    /// </summary>
    /// <param name="timeout">Timeout of the operation.</param>
    /// <param name="interval">Time between retries.</param>
    public static void WaitScrollToNotChange(
        this UITestContext context,
        TimeSpan? timeout = null,
        TimeSpan? interval = null)
    {
        Point? lastScrollPosition = null;

        context.DoWithRetriesOrFail(
            () =>
            {
                if (lastScrollPosition is null)
                {
                    lastScrollPosition = context.GetScrollPosition();
                    return false;
                }

                var currentScrollPosition = context.GetScrollPosition();

                var ready = lastScrollPosition == currentScrollPosition;

                lastScrollPosition = currentScrollPosition;

                context.TriggerHtmlReload();

                return ready;
            },
            timeout,
            interval,
            _ => "The scrolling didn't finish within the time limit.");
    }

    // The timeout for this existence check needs to be significantly smaller than the timeout of the whole retry logic,
    // so actually multiple tries can happen.
    private static TimeSpan GetExistsTimeout(UITestContext context, TimeSpan? timeout) =>
        (timeout ?? context.Configuration.TimeoutConfiguration.RetryTimeout) / 5;

    private static bool ExistsWithin(
        UITestContext context,
        By elementToWaitFor,
        TimeSpan existsTimeout,
        TimeSpan? interval = null) =>
        context.Exists(elementToWaitFor.Safely().Within(
            existsTimeout,
            interval ?? context.Configuration.TimeoutConfiguration.RetryInterval));

    private static bool MissingWithin(
        UITestContext context,
        By elementToWaitForGoMissing,
        TimeSpan existsTimeout,
        TimeSpan? interval = null) =>
        context.Missing(elementToWaitForGoMissing.Safely().Within(
            existsTimeout,
            interval ?? context.Configuration.TimeoutConfiguration.RetryInterval));

    private static string ComputeElementImageHash(this UITestContext context, IWebElement? element)
    {
        if (context.Driver is not ITakesScreenshot) return string.Empty;

        using var elementImage = context.TakeElementScreenshot(element);
        using var elementImageStream = new MemoryStream();

        elementImage.Save(elementImageStream, PngFormat.Instance);
        return ComputeSha256Hash(elementImageStream);
    }

    private static string ComputeSha256Hash(Stream stream)
    {
        using var sha256Hash = SHA256.Create();

        return string.Concat(
            sha256Hash.ComputeHash(stream)
                .Select(item => item.ToString("x2", CultureInfo.InvariantCulture)));
    }
}

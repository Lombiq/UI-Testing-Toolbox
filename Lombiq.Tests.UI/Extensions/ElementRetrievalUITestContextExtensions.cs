using Atata;
using Lombiq.Tests.UI.Services;
using OpenQA.Selenium;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;

namespace Lombiq.Tests.UI.Extensions;

/// <summary>
/// Extension methods to retrieve elements using Atata helpers. See the Atata docs (<see
/// href="https://github.com/atata-framework/atata-webdriverextras#usage"/>) for more information on what you can do
/// with these.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="ISearchContextExtensions"/> from Atata.WebDriverExtras can't be directly used because that wouldn't use
/// our timeout configurations. Thus using the methods that it uses.
/// </para>
/// </remarks>
[SuppressMessage(
    "StyleCop.CSharp.ReadabilityRules",
    "SA1134:Attributes should not share line",
    Justification = "We use [StackTraceHidden] for lambdas to avoid polluting the stack trace.")]
public static class ElementRetrievalUITestContextExtensions
{
    /// <summary>
    /// Retrieves the matching element with retries within the configured timeout, also retrying if it throws <see
    /// cref="StaleElementReferenceException" />.
    /// </summary>
    /// <remarks><para>
    /// This method always throws if there were no results found. (In theory <see cref="IWebElement.FindElement"/>
    /// should never return <see langword="null" />, although some drivers still do so we are throwing <see
    /// cref="ShouldAssertException"/> when that happens.) Use <see cref="GetMaybe"/> instead, if your <paramref
    /// name="by"/> is allowed to return <see langword="null"/>.
    /// </para></remarks>
    public static IWebElement Get(this UITestContext context, By by) =>
        context
            .RetrieveWithRetriesIfStaleOrFail([StackTraceHidden] () =>
                context.ExecuteLogged(nameof(Get), by, [StackTraceHidden] () => context.CreateSearchContext().FindElement(by)))
            .ShouldNotBeNull($"Couldn't find element for {by}");

    /// <summary>
    /// Retrieves the matching element with retries within the configured timeout, also retrying if it throws <see
    /// cref="StaleElementReferenceException" />.
    /// </summary>
    public static IWebElement? GetMaybe(this UITestContext context, By by) =>
        context.RetrieveWithRetriesIfStaleOrFail([StackTraceHidden] () =>
                context.ExecuteLogged<IWebElement?>(nameof(GetMaybe), by, [StackTraceHidden] () =>
                    context.CreateSearchContext().FindElement(by))); // Note: FindElement actually can return null.

    /// <summary>
    /// Retrieves the matching element's trimmed text content with retries within the configured timeout, also retrying
    /// if it throws <see cref="StaleElementReferenceException" />.
    /// </summary>
    public static string GetText(this UITestContext context, By by) =>
        context.RetrieveWithRetriesIfStaleOrFail([StackTraceHidden] () => context.GetMaybe(by)?.GetTextTrimmed() ?? string.Empty);

    /// <summary>
    /// Retrieves all the matching elements with retries within the configured timeout, also retrying if it throws <see
    /// cref="StaleElementReferenceException" />. Don't use this for existence check, use <see
    /// cref="CheckExistence(UITestContext, By, bool)"/>, <see cref="Exists(UITestContext, By)"/>, and <see
    /// cref="Missing(UITestContext, By)"/> instead.
    /// </summary>
    public static ReadOnlyCollection<IWebElement> GetAll(this UITestContext context, By by) =>
        context.RetrieveWithRetriesIfStaleOrFail([StackTraceHidden] () =>
            context.ExecuteLogged(nameof(GetAll), by, [StackTraceHidden] () => context.CreateSearchContext().FindElements(by)));

    /// <summary>
    /// Retrieves all the matching elements with retries within the configured timeout. At least 1 item must exist
    /// otherwise it will throw <see cref="NotFoundException"/>. Also retries if it throws <see
    /// cref="StaleElementReferenceException" />.
    /// </summary>
    public static ReadOnlyCollection<IWebElement> GetAllWhenOneExists(this UITestContext context, By by) =>
        context.RetrieveWithRetriesIfStaleOrFail([StackTraceHidden] () =>
        {
            context.Exists(by).ShouldBeTrue();
            return context.GetAll(by);
        });

    /// <summary>
    /// Conditionally checks the existence of the element with retries within the configured timeout, also retrying if
    /// it throws <see cref="StaleElementReferenceException" />. Depending on the configuration of <paramref name="by"/>
    /// will return a value indicating the element's existence or will throw an exception if it wasn't the expected
    /// case. For details see <see href="https://github.com/atata-framework/atata-webdriverextras#usage"/>.
    /// </summary>
    public static bool CheckExistence(this UITestContext context, By by, bool exists) =>
        context.RetrieveWithRetriesIfStaleOrFail([StackTraceHidden] () => exists ? context.Exists(by) : context.Missing(by));

    /// <summary>
    /// Checks the existence of the element with retries within the configured timeout, also retrying if it throws <see
    /// cref="StaleElementReferenceException" />. Depending on the configuration of <paramref name="by"/> will return a
    /// value indicating whether the element exists or will throw an exception if it doesn't. For details see <see
    /// href="https://github.com/atata-framework/atata-webdriverextras#usage"/>.
    /// </summary>
    public static bool Exists(this UITestContext context, By by) =>
        context.RetrieveWithRetriesIfStaleOrFail([StackTraceHidden] () =>
        context.ExecuteLogged(nameof(Exists), by, [StackTraceHidden] () => context.CreateSearchContext().Exists(by)));

    /// <summary>
    /// Checks the existence of the element with retries within the configured timeout, also retrying if it throws <see
    /// cref="StaleElementReferenceException" />. Depending on the configuration of <paramref name="by"/> will return a
    /// value indicating whether the element is missing or will throw an exception if it doesn't. For details see <see
    /// href="https://github.com/atata-framework/atata-webdriverextras#usage"/>.
    /// </summary>
    public static bool Missing(this UITestContext context, By by) =>
        context.RetrieveWithRetriesIfStaleOrFail(() =>
            context.ExecuteLogged(nameof(Missing), by, [StackTraceHidden] () => context.CreateSearchContext().Missing(by)));

    /// <summary>
    /// Verifies that the document title is not empty.
    /// </summary>
    /// <exception cref="ShouldAssertException">
    /// Thrown if the <see cref="UITestContext.Driver"/> is <see langword="null"/>, or if the <see
    /// cref="IWebDriver.Title"/> is <see langword="null"/> or whitespace. If the <paramref name="shouldContain"/> is
    /// specified, then it's also thrown if the title doesn't contain it.
    /// </exception>
    /// <returns>The value of the document title.</returns>
    public static string ShouldHaveTitle(this UITestContext context, string? shouldContain = null)
    {
        var title = context.Driver.Title;
        title.ShouldNotBeNullOrWhiteSpace("The page title is empty. Possible broken layout rendering.");

        if (!string.IsNullOrWhiteSpace(shouldContain))
        {
            title.ShouldContain(shouldContain);
        }

        return title;
    }

    /// <summary>
    /// Verifies that the current page doesn't show any validation error notifications, also retrying if it throws <see
    /// cref="StaleElementReferenceException" />.
    /// </summary>
    public static void ShouldHaveNoValidationErrors(this UITestContext context) =>
        context.DoWithRetriesIfStaleOrFail([StackTraceHidden] () => context.Missing(By.CssSelector(".validation-summary-errors li")));

    /// <summary>
    /// Verifies that publishing a content item has succeeded. No warning or error messages are allowed, also retrying
    /// if it throws <see cref="StaleElementReferenceException" />.
    /// </summary>
    /// <param name="matchText">If not <see langword="null"/> or empty, the element should contain its value.</param>
    /// <param name="within">If not <see langword="null"/>, the element will be searched for that long.</param>
    public static void ShouldBeSuccess(this UITestContext context, string? matchText = null, TimeSpan? within = null)
    {
        context.Missing(By.CssSelector(".message-warning"));
        context.Missing(By.CssSelector(".message-error"));
        context.SuccessMessageExists(matchText, within);
    }

    /// <summary>
    /// Verifies that publishing a content item has succeeded, where warning or error messages are allowed to show, also
    /// retrying if it throws <see cref="StaleElementReferenceException" />.
    /// </summary>
    /// <param name="matchText">If not <see langword="null"/> or empty, the element should contain its value.</param>
    /// <param name="within">If not <see langword="null"/>, the element will be searched for that long.</param>
    public static void SuccessMessageExists(this UITestContext context, string? matchText = null, TimeSpan? within = null)
    {
        var by = By.CssSelector(".message-success");
        if (within is { } timeSpan) by = by.Within(timeSpan);

        var element = context.GetMaybe(by);
        if (!string.IsNullOrEmpty(matchText))
        {
            var text = element?.GetTextTrimmed();
            text.ShouldNotBeNullOrEmpty();
            text.ShouldContain(matchText);
        }
    }

    /// <summary>
    /// Check if error message is shown, also retrying if it throws <see cref="StaleElementReferenceException" />.
    /// </summary>
    /// <param name="errorMessage">Error message to look for.</param>
    public static void ErrorMessageExists(this UITestContext context, string errorMessage) =>
        context.GetText(By.CssSelector(".validation-summary-errors li")).ShouldBe(errorMessage);

    /// <summary>
    /// Retrieves the elements according to <paramref name="by"/> and matches their text content against <paramref
    /// name="toMatch"/>. Both the text contents and <paramref name="toMatch"/> strings are trimmed. If an item in
    /// <paramref name="toMatch"/> is <see langword="null"/> it's ignored among the result elements too. Every other
    /// item is converted to string, using invariant culture where possible. Also retries if it throws <see
    /// cref="StaleElementReferenceException" />.
    /// </summary>
    public static void VerifyElementTexts(this UITestContext context, By by, params object?[] toMatch)
    {
        // Ensure content is loaded first.
        context.DoWithRetriesOrFail(
            () => !string.IsNullOrEmpty(context.GetText(by)),
            getCustomMessage: _ => $"Couldn't find element matching {by}, or it's inner text is empty.");

        var dontCare = toMatch
            .Select((item, index) => item == null ? index : -1)
            .Where(index => index >= 0)
            .ToList();
        var target = toMatch
#pragma warning disable MA0185 // doesn't apply: item is an arbitrary object that can hold culture-sensitive data at runtime.
            .Select(item => item == null ? null : string.Create(CultureInfo.InvariantCulture, $"{item}"))
#pragma warning restore MA0185
            .Select(item => item?.Trim() ?? string.Empty)
            .ToArray();

        context
            .GetAll(by)
            .Select((element, index) => dontCare.Contains(index) ? string.Empty : element.GetTextTrimmed())
            .ToArray()
            .ShouldBe(target);
    }

    /// <inheritdoc cref="VerifyElementTexts(UITestContext, By, object[])"/>
    public static void VerifyElementTexts(this UITestContext context, By by, IEnumerable<object?> toMatch) =>
        VerifyElementTexts(context, by, toMatch is object?[] array ? array : toMatch.ToArray());

    private static IExtendedSearchContext CreateSearchContext(this UITestContext context)
    {
        // Http client doesn't need retries.
        if (context.Driver is HttpClientDriver driver)
        {
            return driver;
        }

        return new ExtendedSearchContext<IWebDriver>(
                context.Driver,
                context.Configuration.TimeoutConfiguration.RetryTimeout,
                context.Configuration.TimeoutConfiguration.RetryInterval);
    }
}

using Atata;
using Lombiq.HelpfulLibraries.Common.Utilities;
using Lombiq.Tests.UI.Extensions;
using Lombiq.Tests.UI.Services;
using OpenQA.Selenium;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Threading.Tasks;

namespace Lombiq.Tests.UI.MonkeyTesting;

internal sealed class MonkeyTester
{
    private readonly UITestContext _context;
    private readonly MonkeyTestingOptions _options;
    private readonly NonSecurityRandomizer _randomizer;
    private readonly List<PageMonkeyTestInfo> _visitedPages = [];

    private ILogManager Log => _context.Scope.AtataContext?.Log ?? NullLogManager.Instance;

    internal MonkeyTester(UITestContext context, MonkeyTestingOptions? options = null)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _options = options ?? new MonkeyTestingOptions();
        _randomizer = new NonSecurityRandomizer(_options.BaseRandomSeed);
    }

    internal Task TestOnePageAsync(int? randomSeed = null) =>
        Log.ExecuteSectionAsync(
            new LogSection("Execute monkey testing against one page"),
            async () =>
            {
                WriteOptionsToLog();

                var pageTestInfo = GetCurrentPageTestInfo();

                if (randomSeed is null) await TestCurrentPageAsync(pageTestInfo);
                else await TestCurrentPageWithRandomSeedAsync(pageTestInfo, randomSeed.Value);
            });

    internal Task TestRecursivelyAsync() =>
        Log.ExecuteSectionAsync(
            new LogSection("Execute monkey testing recursively"),
            async () =>
            {
                WriteOptionsToLog();

                var pageTestInfo = GetCurrentPageTestInfo();
                await TestCurrentPageAsync(pageTestInfo);

                while (true)
                {
                    pageTestInfo = GetCurrentPageTestInfo();

                    if (CanTestPage(pageTestInfo))
                    {
                        await TestCurrentPageAsync(pageTestInfo);
                    }
                    else if (TryGetAvailablePageToTest(out var availablePageToTest))
                    {
                        await _context.GoToAbsoluteUrlAsync(availablePageToTest.Url);

                        await TestCurrentPageAsync(availablePageToTest);
                    }
                    else
                    {
                        return;
                    }
                }
            });

    private void WriteOptionsToLog() =>
        Log.Trace(@$"Monkey testing options:
- {nameof(MonkeyTestingOptions.BaseRandomSeed)}={_options.BaseRandomSeed.ToTechnicalString()}
- {nameof(MonkeyTestingOptions.PageTestTime)}={_options.PageTestTime.ToShortIntervalString()}
- {nameof(MonkeyTestingOptions.PageMarkerPollingInterval)}={_options.PageMarkerPollingInterval.ToShortIntervalString()}
- {nameof(MonkeyTestingOptions.GremlinsSpecies)}={string.Join(", ", _options.GremlinsSpecies)}
- {nameof(MonkeyTestingOptions.GremlinsMogwais)}={string.Join(", ", _options.GremlinsMogwais)}
- {nameof(MonkeyTestingOptions.GremlinsAttackDelay)}={_options.GremlinsAttackDelay.ToShortIntervalString()}");

    private bool CanTestPage(PageMonkeyTestInfo? pageTestInfo)
    {
        if (pageTestInfo is null) return false;

        var canTest = pageTestInfo.HasTimeToTest && ShouldTestPageUrl(pageTestInfo.Url);

        if (!canTest)
        {
            Log.Info(
                !pageTestInfo.HasTimeToTest
                ? $"Available monkey testing time for \"{pageTestInfo.SanitizedUrl}\" is up and thus testing is complete."
                : $"Navigated to \"{pageTestInfo.Url}\" that should not be tested.");
        }

        return canTest;
    }

    private bool ShouldTestPageUrl(Uri url) => _options.UrlFilters.TrueForAll(filter => filter.AllowUrl(_context, url));

    private bool TryGetAvailablePageToTest([NotNullWhen(true)] out PageMonkeyTestInfo? pageTestInfo)
    {
        pageTestInfo = _visitedPages.Find(pageInfo => pageInfo.HasTimeToTest);
        return pageTestInfo != null;
    }

    private PageMonkeyTestInfo? GetCurrentPageTestInfo()
    {
        if (Uri.TryCreate(_context.Driver?.Url, UriKind.Absolute, out var url) || url is null)
        {
            return null;
        }

        var sanitizedUrl = SanitizeUrl(url);

        var pageTestInfo = _visitedPages.Find(pageInfo => pageInfo.SanitizedUrl == sanitizedUrl)
            ?? new PageMonkeyTestInfo(url, sanitizedUrl, _options.PageTestTime);

        Log.Info($"Current page is \"{pageTestInfo.SanitizedUrl}\".");

        return pageTestInfo;
    }

    private Uri SanitizeUrl(Uri url)
    {
        foreach (var sanitizer in _options.UrlSanitizers) url = sanitizer.Sanitize(_context, url);

        return url;
    }

    private Task TestCurrentPageAsync(PageMonkeyTestInfo? pageTestInfo)
    {
        var randomSeed = GetRandomSeed();

        return TestCurrentPageWithRandomSeedAsync(pageTestInfo, randomSeed);
    }

    private Task TestCurrentPageWithRandomSeedAsync(PageMonkeyTestInfo? pageTestInfo, int randomSeed)
    {
        if (pageTestInfo == null) return Task.CompletedTask;

        Log.ExecuteSection(
            new LogSection(
                $"Monkey test \"{pageTestInfo.SanitizedUrl}\" within {pageTestInfo.TimeToTest.ToShortIntervalString()} " +
                $"with {randomSeed.ToTechnicalString()} random seed."),
            () =>
            {
                var pageTestTimeLeft = TestCurrentPageAndMeasureTestTimeLeft(pageTestInfo.TimeToTest, randomSeed);
                pageTestInfo.TimeToTest = pageTestTimeLeft;
                if (!_visitedPages.Contains(pageTestInfo)) _visitedPages.Add(pageTestInfo);
            });

        return _context.TriggerAfterPageChangeEventAsync();
    }

    private int GetRandomSeed() => _randomizer.Get();

    private TimeSpan TestCurrentPageAndMeasureTestTimeLeft(TimeSpan testTime, int randomSeed)
    {
        // If Gremlin interactions cause the new tabs/windows to open, we need to switch back to the original one.
        _context.SwitchToCurrentWindow();

        // There might be scripts on the page that interfere with Gremlins.js, so we prepare the page first.
        // Errors like "Uncaught ReferenceError: gremlins is not defined" can happen otherwise.
        _context.ExecuteScript(GremlinsScripts.GremlinsPrepareScript);

        _context.ExecuteScript(GremlinsScripts.GremlinsScript);

        var gremlinsRunScript = BuildGremlinsRunScript(testTime, randomSeed);
        _context.ExecuteScript(gremlinsRunScript);

        var testTimeLeft = MeasureTimeLeftOfMeetingPredicate(
            _context.Driver,
            driver => driver != null && !(bool)driver.ExecuteScript(GremlinsScripts.GetAreGremlinsRunningScript),
            timeout: testTime,
            pollingInterval: _options.PageMarkerPollingInterval);

        _context.SwitchToCurrentWindow();

        _context.ExecuteScript(GremlinsScripts.StopGremlinsScript);

        WaitForGremlinsIndicatorsToDisappear();

        var lastGremlinsClickLogMessage = (string)_context.ExecuteScript(GremlinsScripts.GetLastGremlinsClickLogMessageScript);

        if (!string.IsNullOrEmpty(lastGremlinsClickLogMessage))
            Log.Info($"Last Gremlins click: {lastGremlinsClickLogMessage}.");

        return testTimeLeft;
    }

    private void WaitForGremlinsIndicatorsToDisappear() =>
        _context.Driver?.Missing(
            By.CssSelector("body>div[style^='z-index: 2000;']")
                .Within(TimeSpan.FromSeconds(10))
                .OfAnyVisibility());

    private string BuildGremlinsRunScript(TimeSpan testTime, int randomSeed) =>
        new GremlinsScripts.RunScriptBuilder
        {
            Species = [.. _options.GremlinsSpecies],
            Mogwais = [.. _options.GremlinsMogwais],
            NumberOfAttacks = (int)(testTime.TotalMilliseconds / _options.GremlinsAttackDelay.TotalMilliseconds),
            AttackDelay = (int)_options.GremlinsAttackDelay.TotalMilliseconds,
            RandomSeed = randomSeed,
        }
        .Build();

    private TimeSpan MeasureTimeLeftOfMeetingPredicate(
        IWebDriver? webDriver,
        Func<IWebDriver?, bool> predicate,
        TimeSpan timeout,
        TimeSpan pollingInterval,
        int maxRetries = 3)
    {
        var wait = new SafeWait<IWebDriver?>(webDriver)
        {
            Timeout = timeout,
            PollingInterval = pollingInterval,
        };

        var stopwatch = Stopwatch.StartNew();
        var retryCount = 1;
        var success = false;

        // After a ChromeDriver update the following exception can happen:
        // "OpenQA.Selenium.UnsupportedOperationException : aborted by navigation: loader has changed while resolving
        // nodes". The only solution right now is to retry. The retry logic can be removed if
        // https://issuetracker.google.com/issues/391907160 is fixed.
        while (retryCount <= maxRetries && !success)
        {
            try
            {
                wait.Until(predicate);

                success = true;
            }

            // Using the general Exception type, since the same problem "aborted by navigation" can happen under
            // multiple exception types.
            catch (Exception exception)
            when (exception.Message.Contains("aborted by navigation"))
            {
                Log.Warn($"Executing \"wait.Until(predicate)\" failed (attempt {retryCount.ToTechnicalString()}" +
                    $"/{maxRetries.ToTechnicalString()}): {exception.Message}");

                if (retryCount == maxRetries) throw;
                retryCount++;
            }
        }

        stopwatch.Stop();
        var timeLeft = timeout - stopwatch.Elapsed;
        return timeLeft > TimeSpan.Zero ? timeLeft : TimeSpan.Zero;
    }
}

using Lombiq.Tests.UI.Constants;
using Lombiq.Tests.UI.Extensions;
using Lombiq.Tests.UI.Models;
using Lombiq.Tests.UI.SecurityScanning;
using Lombiq.Tests.UI.Services.GitHub;
using Lombiq.Tests.UI.SqlQueryMonitoring.Services;
using OpenQA.Selenium;
using OpenQA.Selenium.BiDi.Log;
using OpenQA.Selenium.BiDi.Network;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Xunit;
using LogLevel = Microsoft.Extensions.Logging.LogLevel;

namespace Lombiq.Tests.UI.Services;

public enum Browser
{
    // Chrome will be the default. Either don't change it being the first here, or assign 0 to it if you do.
    Chrome,
    Edge,
    Firefox,

    /// <summary>
    /// No browser will be used. Useful for testing things that don't require a browser, like API endpoints or running
    /// security scans.
    /// </summary>
    None,
}

public class OrchardCoreUITestExecutorConfiguration
{
    /// <summary>
    /// Gets or sets the minimum log level which is included in the application logs. The default value is <see
    /// cref="LogLevel.Warning"/>, meaning that the presence of both warnings and errors can fail the test. Set this to
    /// <see cref="LogLevel.Error"/> if you only want to fail when errors are logged.
    /// </summary>
    public LogLevel MinimumLogLevel { get; set; } = LogLevel.Warning;

    public static readonly Func<IWebApplicationInstance, Task> AssertAppLogsAreEmptyAsync =
        app => app.Supports.Logs ? app.LogsShouldBeEmptyAsync(TestContext.Current.CancellationToken) : Task.CompletedTask;

    [Obsolete(
        $"Use {nameof(CreateAssertAppLogsAsyncFromConfiguration)} instead. The \"Skipping feature\" warning is " +
        $"skipped by a default application log filter in {nameof(AppLogFilters)}.")]
    public static readonly Func<IWebApplicationInstance, Task> AssertAppLogsCanContainFeatureSkipAsync =
        app => app.Supports.Logs
            ? app.LogsShouldNotContainAsync(
                entry =>
                    entry.Level >= LogLevel.Warning &&
                    entry.Message != "Skipping feature 'OrchardCore.Tenants' as it is allowed on the default tenant only.",
                TestContext.Current.CancellationToken)
            : Task.CompletedTask;

    public static readonly Action<IReadOnlyList<BrowserLogEntry>> AssertBrowserLogIsEmpty =
        logEntries => logEntries.ShouldBeEmpty(logEntries.ToFormattedString());

    /// <summary>
    /// The default browser log filter. Ignores logs below <see cref="Level.Warn"/>.
    /// </summary>
    public static readonly Func<BrowserLogEntry, bool> IsNonSuccessBrowserLogEntry =
        entry => entry.Level >= Level.Warn;

    /// <summary>
    /// This filter only keeps unexpected non-success HTTP responses. See below for the list of what it excludes.
    /// </summary>
    /// <remarks><para>
    /// <list type="bullet">
    ///     <item>
    ///         <description>HTTP response status 2XX: Successful responses.</description>
    ///     </item>
    ///     <item>
    ///         <description>
    ///             HTTP response status 3XX: Redirection messages, which the client automatically follows up.
    ///         </description>
    ///     </item>
    ///     <item>
    ///     <item>
    ///         <description>
    ///             HTTP response status 404 when the URL ends with /favicon.ico: Browsers preemptively send this
    ///             request, even if a favicon is declared to be under a different URL inside the page's HTML code.
    ///         </description>
    ///     </item>
    ///         <description>
    ///             HTTP response status 422: The <see cref="HttpStatusCode.UnprocessableContent"/> indicates a request
    ///             that is "well-formed but was unable to be followed due to semantic errors" (source: MDN). Orchard
    ///             Core uses it to indicate an XHR request with unfinished data, such as by
    ///             "~/OrchardCore.ContentPreview/Preview/Draft" so this code is not a reliable indicator of failure.
    ///         </description>
    ///     </item>
    /// </list>
    /// </para></remarks>
    public static readonly Func<ResponseCompletedEventArgs, bool> IsNonSuccessResponse = e =>
        e.Response.Status is (< 200 or >= 400) and not 422 &&
        !(e.Response.Status == 404 && e.Response.Url.EndsWithOrdinalIgnoreCase("/favicon.ico"));

    public static readonly Action<IReadOnlyList<ResponseData>> AssertResponseLogIsEmpty =
        responses => responses.ShouldBeEmpty(responses.ToFormattedString());

    private CancellationToken _testCancellationToken;

    /// <summary>
    /// Gets the global events available during UI test execution.
    /// </summary>
    public UITestExecutionEvents Events { get; } = new();

    /// <summary>
    /// Gets a dictionary storing some custom configuration data.
    /// </summary>
    [SuppressMessage(
        "Design",
        "MA0016:Prefer return collection abstraction instead of implementation",
        Justification = "Deliberately modifiable by consumer code.")]
    public Dictionary<string, object> CustomConfiguration { get; } = [];

    public BrowserConfiguration BrowserConfiguration { get; set; } = new();
    public TimeoutConfiguration TimeoutConfiguration { get; set; } = TimeoutConfiguration.Default;
    public AtataConfiguration AtataConfiguration { get; set; } = new();
    public OrchardCoreConfiguration OrchardCoreConfiguration { get; set; }

    public int MaxRetryCount { get; set; } =
        TestConfigurationManager.GetIntConfiguration(
            $"{nameof(OrchardCoreUITestExecutorConfiguration)}:{nameof(MaxRetryCount)}",
            2);

    public TimeSpan RetryInterval { get; set; } =
        TimeSpan.FromSeconds(TestConfigurationManager.GetIntConfiguration(
            $"{nameof(OrchardCoreUITestExecutorConfiguration)}:RetryIntervalSeconds",
            0));

    /// <summary>
    /// Gets or sets the async function used to assert app log validity (i.e., no error logs). The default value is <see
    /// cref="AssertAppLogsCanContainFeatureSkipAsync"/> and you should avoid changing this, when possible.
    /// </summary>
    public Func<IWebApplicationInstance, Task> AssertAppLogsAsync { get; set; }

    public IDictionary<string, Func<IApplicationLogEntry, bool>> AppLogFilters { get; } = new Dictionary<string, Func<IApplicationLogEntry, bool>>
    {
        // OC simply skips "default tenant only" features when they are enabled via recipe in another tenant. This is
        // not a problem and working around it would make the recipes unnecessarily complicated.
        ["Skipping feature 'OrchardCore.Tenants'"] = entry =>
            entry.Message != "Skipping feature 'OrchardCore.Tenants' as it is allowed on the default tenant only.",
        // This is a warning about the environment, so the test shouldn't fail because of it.
        ["DevTools version"] = entry => !(
            entry.Level == LogLevel.Warning &&
            entry.Exception is WebDriverException &&
            entry.Exception.Message.Contains("DevTools version is not in the supported range.")),
    };

    /// <summary>
    /// Gets a collection of delegate that selects which response data get saved to <see
    /// cref="UITestContext.CumulativeBrowserLog"/>. If there are more than one, all of them must return <see
    /// langword="true"/>.
    /// </summary>
    public IDictionary<string, Func<BrowserLogEntry, bool>> BrowserLogFilters { get; } = new Dictionary<string, Func<BrowserLogEntry, bool>>
    {
        [nameof(BrowserLogFilter)] = IsNonSuccessBrowserLogEntry,
    };

    /// <summary>
    /// Gets or sets the primary delegate that selects which response data get saved to <see
    /// cref="UITestContext.CumulativeBrowserLog"/>.
    /// </summary>
    public Func<BrowserLogEntry, bool> BrowserLogFilter
    {
        get => BrowserLogFilters[nameof(BrowserLogFilter)];
        set => BrowserLogFilters[nameof(BrowserLogFilter)] = value;
    }

    public Action<IReadOnlyList<BrowserLogEntry>> AssertBrowserLog { get; set; } = AssertBrowserLogIsEmpty;

    /// <summary>
    /// Gets the delegates that select which response data get saved to <see
    /// cref="UITestContext.CumulativeResponseLog"/>.
    /// </summary>
    public IDictionary<string, Func<ResponseCompletedEventArgs, bool>> ResponseLogFilters { get; } =
        new Dictionary<string, Func<ResponseCompletedEventArgs, bool>>
        {
            [nameof(IsNonSuccessResponse)] = IsNonSuccessResponse,
            ["Ignore missing favicon."] = eventArgs => !eventArgs.Response.Url.ContainsOrdinalIgnoreCase("favicon.ico"),
        };

    public Action<IReadOnlyList<ResponseData>> AssertResponseLog { get; set; } = AssertResponseLogIsEmpty;

    public required ITestOutputHelper TestOutputHelper { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether to report <see
    /// href="https://www.jetbrains.com/help/teamcity/reporting-test-metadata.html">test metadata</see> to TeamCity as
    /// <see href="https://www.jetbrains.com/help/teamcity/service-messages.html">service messages</see>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// For this to properly work the build artifacts should be configured to contain the TestDumps folder (it can also
    /// contain other folders but it must contain a folder called "TestDumps", e.g.: <c>+:TestDumps =&gt; TestDumps</c>.
    /// </para>
    /// </remarks>
    public bool ReportTeamCityMetadata { get; set; } =
        TestConfigurationManager.GetBoolConfiguration("OrchardCoreUITestExecutorConfiguration:ReportTeamCityMetadata", defaultValue: false);

    /// <summary>
    /// Gets or sets a value indicating whether, when running in a GitHub Actions workflow, the workflow run output
    /// should be extended with test-level grouping and error annotations.
    /// </summary>
    public bool ExtendGitHubActionsOutput { get; set; } = true;

    public GitHubActionsOutputConfiguration GitHubActionsOutputConfiguration { get; set; } = new();

    /// <summary>
    /// Gets or sets the configuration for the initial setup of the Orchard Core app under test.
    /// </summary>
    public OrchardCoreSetupConfiguration SetupConfiguration { get; set; } = new();

    public UITestExecutorTestDumpConfiguration TestDumpConfiguration { get; set; } = new();

    /// <summary>
    /// Gets or sets a value indicating whether to launch and use a local SMTP service to test sending out e-mails. When
    /// enabled, the necessary configuration will be automatically passed to the tested app. See <see
    /// cref="SmtpServiceConfiguration"/> on configuring this.
    /// </summary>
    public bool UseSmtpService { get; set; }

    public SmtpServiceConfiguration SmtpServiceConfiguration { get; set; } = new();

    public AccessibilityCheckingConfiguration AccessibilityCheckingConfiguration { get; set; } = new();

    public HtmlValidationConfiguration HtmlValidationConfiguration { get; set; } = new();

    public SqlQueryMonitoringConfiguration SqlQueryMonitoringConfiguration { get; set; } = new();

    public SecurityScanningConfiguration SecurityScanningConfiguration { get; set; } = new();

    /// <summary>
    /// Gets or sets a value indicating whether the test should verify the Orchard Core logs and the browser logs for
    /// errors after every page load. When enabled and there is an error the test is failed immediately which prevents
    /// false errors related to some expected web element not being present on the error page. Defaults to <see
    /// langword="true"/>.
    /// </summary>
    public bool RunAssertLogsOnAllPageChanges { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether to use SQL Server as the app's database instead of the default SQLite.
    /// See <see cref="SqlServerDatabaseConfiguration"/> on configuring this.
    /// </summary>
    public bool UseSqlServer { get; set; }

    public SqlServerConfiguration SqlServerDatabaseConfiguration { get; set; } = new();

    /// <summary>
    /// Gets or sets a value indicating whether to use Azure Blob Storage as the app's file storage instead of the
    /// default local file system. When enabled, the necessary configuration will be automatically passed to the tested
    /// app. See <see cref="AzureBlobStorageConfiguration"/> on configuring this.
    /// </summary>
    public bool UseAzureBlobStorage { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether Elasticsearch will be used. When enabled, the test will assign a unique
    /// prefix to the index, ensure that Elasticsearch caches are flushed before starting the test, and clean up the
    /// indexes under the unique prefix at the end.
    /// </summary>
    public bool UseElasticsearch { get; set; }

    public AzureBlobStorageConfiguration AzureBlobStorageConfiguration { get; set; } = new();

    /// <summary>
    /// Gets or sets configuration for the <c>Lombiq.Tests.UI.Shortcuts</c> module. Note that you have to have it
    /// enabled in the app for these to work.
    /// </summary>
    public ShortcutsConfiguration ShortcutsConfiguration { get; set; } = new();

    /// <summary>
    /// Gets or sets a <see cref="CancellationToken"/> that cancels the test execution.
    /// </summary>
    // TestContext.Current shouldn't be cached, it always needs to be accessed as needed. So, we can't use a simple
    // property here.
    public CancellationToken TestCancellationToken
    {
        get => _testCancellationToken == default ? TestContext.Current.CancellationToken : _testCancellationToken;
        set => _testCancellationToken = value;
    }

    /// <summary>
    /// Gets or sets the value which will be copied into <see cref="UITestContext.TempDirectoryPath"/> upon creation.
    /// </summary>
    public string? TempDirectoryPath { get; set; }

    public OrchardCoreUITestExecutorConfiguration()
    {
        AssertAppLogsAsync = CreateAssertAppLogsAsyncFromConfiguration(this);
        OrchardCoreConfiguration = new();
    }

    /// <summary>
    /// Applies <see cref="AppLogFilters"/> to the <paramref name="logs"/>.
    /// </summary>
    public async Task<IEnumerable<IApplicationLog>> FilterAppLogsAsync(IEnumerable<IApplicationLog> logs) =>
        await logs.AwaitEachAsync(log => MemoryApplicationLog.FromLogAsync(log, AppLogFilters.Values));

    /// <summary>
    /// Gets <see cref="TempDirectoryPath"/> if it's not <see langword="null"/>, otherwise gets the path of the <see
    /// cref="DirectoryPaths.Temp"/> in the current directory.
    /// </summary>
    public string GetTempDirectoryPathWithFallback(params string[] subDirectories) =>
        GetTempDirectoryPathWithFallback(TempDirectoryPath, subDirectories);

    /// <summary>
    /// Gets <paramref name="tempDirectoryPath"/> if it's not <see langword="null"/>, otherwise gets the path of the
    /// <see cref="DirectoryPaths.Temp"/> in the current directory.
    /// </summary>
    public static string GetTempDirectoryPathWithFallback(string? tempDirectoryPath, params string[] subDirectories)
    {
        var path = string.IsNullOrEmpty(tempDirectoryPath)
            ? Path.Combine(Environment.CurrentDirectory, DirectoryPaths.Temp)
            : tempDirectoryPath;

        if (subDirectories.Length > 0) path = Path.Combine([path, .. subDirectories]);

        return path;
    }

    public static Func<IWebApplicationInstance, Task> CreateAssertAppLogsAsyncFromConfiguration(
        OrchardCoreUITestExecutorConfiguration configuration) =>
        app => app.Supports.Logs
            ? app.LogsShouldNotContainAsync(
                entry => entry.Level >= configuration.MinimumLogLevel,
                TestContext.Current.CancellationToken)
            : Task.CompletedTask;
}

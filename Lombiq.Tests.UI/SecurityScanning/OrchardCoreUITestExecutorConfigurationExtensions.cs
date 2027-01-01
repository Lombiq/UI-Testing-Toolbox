using Lombiq.Tests.UI.Extensions;
using Lombiq.Tests.UI.Services;
using Lombiq.Tests.UI.Shortcuts.Controllers;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Xunit;

namespace Lombiq.Tests.UI.SecurityScanning;

public static class OrchardCoreUITestExecutorConfigurationExtensions
{
    public const string SecurityScanAppLogFilterKey = "Security Scan";
    private const string _unhandledExceptionRegex = @"An unhandled exception has occurred while executing the request.\s*";
    private static readonly string[] _permittedErrorLinePatterns =
    [
        // The model binding will throw FormatException exception with this text during ZAP active scan, when the
        // bot tries to send malicious query strings or POST data that doesn't fit the types expected by the model.
        // This is correct, safe behavior and should be logged in production.
        "is not a valid value for Boolean",
        _unhandledExceptionRegex + "System.FormatException: any",
        @"System.FormatException: The input string '[\S\s]+' was not in a correct format.",
        "System.FormatException: The input string 'any",
        // Happens when the static file middleware tries to access a path that doesn't exist or access a file as a
        // directory. Presumably this is an attempt to access protected files using source path manipulation. This
        // is handled by ASP.NET Core and there is nothing for us to worry about.
        "System.IO.IOException: Not a directory",
        "System.IO.IOException: The filename, directory name, or volume label syntax is incorrect",
        "System.IO.DirectoryNotFoundException: Could not find a part of the path",
        "System.IO.IOException: The directory name is invalid.",
        // This happens when a request's model contains a dictionary and a key is missing. While this can be a
        // legitimate application error, during a security scan it's more likely the result of an incomplete
        // artificially constructed request. So the means the ASP.NET Core model binding is working as intended.
        _unhandledExceptionRegex + "System.ArgumentNullException: Value cannot be null. (Parameter 'key')",
        "at Microsoft.AspNetCore.Mvc.ModelBinding",
        // One way to verify correct error handling is to navigate to ~/Lombiq.Tests.UI.Shortcuts/Error/Index, which
        // always throws an exception. This also gets logged but it's expected, so it should be ignored.
        ErrorController.ExceptionMessage,
        // Thrown from Microsoft.AspNetCore.Authentication.AuthenticationService.ChallengeAsync() when ZAP sends
        // invalid authentication challenges.
        "System.InvalidOperationException: No authentication handler is registered for the scheme",
        // If the middleware is enabled, logs like this are emitted next to every exception even if they are
        // already suppressed by one of these patterns.
        "Lombiq.Tests.UI.Shortcuts.Middlewares.ExceptionContextLoggingMiddleware: HTTP request when the exception",
    ];

    /// <summary>
    /// Adds a filter under <see cref="SecurityScanAppLogFilterKey"/> to <see
    /// cref="OrchardCoreUITestExecutorConfiguration.AppLogFilters"/> so it accepts errors in the log caused by the
    /// security scanning.
    /// </summary>
    public static OrchardCoreUITestExecutorConfiguration UseAssertAppLogsForSecurityScan(
        this OrchardCoreUITestExecutorConfiguration configuration,
        params string[] additionalPermittedErrorLinePatterns)
    {
        configuration.AppLogFilters[SecurityScanAppLogFilterKey] =
            CreateSecurityScanAppLogFilter(additionalPermittedErrorLinePatterns);

        return configuration;
    }

    /// <summary>
    /// Permits certain <see cref="LogLevel.Error"/> log messages which represent correct reactions to incorrect or
    /// malicious user behavior during a security scan.
    /// </summary>
    [Obsolete($"Use {nameof(CreateSecurityScanAppLogFilter)} instead.")]
    public static Func<IWebApplicationInstance, Task> CreateAppLogAssertionForSecurityScan(params string[] additionalPermittedErrorLinePatterns)
    {
        var permitted = _permittedErrorLinePatterns.Concat(additionalPermittedErrorLinePatterns).ToList();

        return app => app.Supports.Logs
            ? app.LogsShouldNotContainAsync(
                logEntry =>
                    logEntry.Level >= LogLevel.Error &&
                    !permitted.Any(pattern =>
                        Regex.IsMatch(logEntry.ToString() ?? string.Empty, pattern, RegexOptions.IgnoreCase | RegexOptions.Compiled)),
                TestContext.Current.CancellationToken)
            : Task.CompletedTask;
    }

    /// <inheritdoc cref="CreateAppLogAssertionForSecurityScan"/>
    public static Func<IApplicationLogEntry, bool> CreateSecurityScanAppLogFilter(params IEnumerable<string> additionalPermittedErrorLinePatterns)
    {
        var permitted = _permittedErrorLinePatterns.Concat(additionalPermittedErrorLinePatterns).ToList();

        return logEntry => !permitted.Any(pattern =>
            Regex.IsMatch(logEntry.ToString() ?? string.Empty, pattern, RegexOptions.IgnoreCase | RegexOptions.Compiled));
    }
}

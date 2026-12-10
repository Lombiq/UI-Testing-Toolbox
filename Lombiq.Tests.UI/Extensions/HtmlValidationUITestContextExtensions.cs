using Atata.Cli;
using Atata.HtmlValidation;
using Lombiq.Tests.UI.Exceptions;
using Lombiq.Tests.UI.Models;
using Lombiq.Tests.UI.Services;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Lombiq.Tests.UI.Extensions;

public static class HtmlValidationUITestContextExtensions
{
    /// <summary>
    /// Executes assertions on the result of an HTML markup validation with the html-validate library. Note that you
    /// need to run this after every page load, it won't accumulate during a session.
    /// </summary>
    /// <param name="assertHtmlValidationResultAsync">
    /// The assertion logic to run on the result of an HTML markup validation. If <see langword="null"/> then the
    /// assertion supplied in the context will be used.
    /// </param>
    /// <param name="htmlValidationOptionsAdjuster">
    /// A delegate to adjust the <see cref="HtmlValidationOptions"/> instance supplied in the context.
    /// </param>
    public static async Task AssertHtmlValidityAsync(
        this UITestContext context,
        Action<HtmlValidationOptions>? htmlValidationOptionsAdjuster = null,
        Func<IList<HtmlValidationError>, Task>? assertHtmlValidationResultAsync = null)
    {
        var validationConfiguration = context.Configuration.HtmlValidationConfiguration;
        var validationResult = await context.ValidateHtmlAsync(htmlValidationOptionsAdjuster);
        if (validationResult?.GetParsedErrors().ToList() is not { Count: > 0 } errors) return;

        var filters = validationConfiguration.HtmlValidationFilters;
        assertHtmlValidationResultAsync ??= validationConfiguration.AssertHtmlValidationResultAsync;
        assertHtmlValidationResultAsync ??= errors =>
        {
            var humanReadableErrors = HtmlValidationResultExtensions.GetParsedErrorMessageString(errors);
            var filtersUsedMessage = $"The following {nameof(HtmlValidationConfiguration.HtmlValidationFilters)} were " +
                $"used: {string.Join(", ", filters.Keys)}";

            errors.ShouldBeEmpty(filters.Count > 0 ? $"{humanReadableErrors}\n\n{filtersUsedMessage}" : humanReadableErrors);
            return Task.CompletedTask;
        };

        try
        {
            foreach (var filter in filters.Values.OfType<Func<HtmlValidationError, bool>>())
            {
                errors = errors.Where(filter).ToList();
                if (errors.Count == 0) return;
            }

            if (assertHtmlValidationResultAsync(errors) is { } assertTask)
            {
                await assertTask;
            }
        }
        catch (Exception exception)
        {
            throw new HtmlValidationAssertionException(validationResult, validationConfiguration, exception);
        }
    }

    /// <summary>
    /// Runs an HTML markup validation with the html-validate library. Note that you need to run this after every page
    /// load, it won't accumulate during a session.
    /// </summary>
    /// <param name="htmlValidationOptionsAdjuster">
    /// A delegate to adjust the <see cref="HtmlValidationOptions"/> instance supplied in the context.
    /// </param>
    public static async Task<HtmlValidationResult?> ValidateHtmlAsync(
        this UITestContext context,
        Action<HtmlValidationOptions>? htmlValidationOptionsAdjuster = null)
    {
        var options = context.Configuration.HtmlValidationConfiguration.HtmlValidationOptions.Clone();
        htmlValidationOptionsAdjuster?.Invoke(options);
        try
        {
            return string.IsNullOrWhiteSpace(context.Driver?.PageSource)
                ? null
                : await new HtmlValidator(options).ValidateAsync(context.Driver!.PageSource);
        }
        catch (CliCommandException exception) when (exception.Message.Contains("'EACCES'"))
        {
            throw new InvalidOperationException(
                "Permission error while trying to install \"html-validate\". This is likely an issue with your " +
                "NPM installation. See https://docs.npmjs.com/resolving-eacces-permissions-errors-when-installing-packages-globally " +
                "for information on how to resolve this problem.",
                exception);
        }
    }
}

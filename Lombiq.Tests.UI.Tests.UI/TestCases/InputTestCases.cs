using Atata;
using Lombiq.HelpfulLibraries.OrchardCore.Mvc;
using Lombiq.Tests.UI.Extensions;
using Lombiq.Tests.UI.Services;
using Lombiq.Tests.UI.Shortcuts.Controllers;
using OpenQA.Selenium;
using Shouldly;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace Lombiq.Tests.UI.Tests.UI.TestCases;

/// <summary>
/// Contains test cases related to browser automation and user input. Such as clicking or typing into an input field.
/// </summary>
public static class InputTestCases
{
    /// <summary>
    /// Tests correct behavior when interacting with <c>&lt;input type="number"&gt;</c> fields. This test requires
    /// <c>Lombiq.Tests.UI.Shortcuts</c> to be enabled. This is related to OSOE-1168, where it was established, that
    /// inputting fraction values into a numeric field under Chrome can break.
    /// </summary>
    [SuppressMessage("Performance", "CA1861:Avoid constant arrays as arguments", Justification = "Not applicable in a UI test.")]
    public static Task FillingNumericFieldShouldWorkAsync(UITestBase fixture, string initialCulture, params string[] additionalCultures)
    {
        fixture.AddTest(context => NumericInputTestStepAsync(context, initialCulture));

        foreach (var cultureCode in additionalCultures)
        {
            fixture.AddTest(async context =>
            {
                const string CssPrefix = "#ISite_LocalizationSettings ";
                await context.SignInDirectlyAndGoToAdminRelativeUrlAsync("/Settings/localization");
                await context.SetDropdownByValueAsync(By.CssSelector(CssPrefix + "select"), cultureCode);
                await context.ClickReliablyOnAsync(By.CssSelector(CssPrefix + ".btn-success"));
                await context.ClickReliablyOnAsync(By.CssSelector($"{CssPrefix} input[type='radio'][value='{cultureCode}']"));
                await context.ClickReliablyOnAsync(By.ClassName("save"));
            });
            fixture.AddTest(context => NumericInputTestStepAsync(context, cultureCode));
        }
        return fixture.RunAsync();
    }

    private static async Task NumericInputTestStepAsync(UITestContext context, string cultureCode)
    {
        var culture = CultureInfo.GetCultureInfo(cultureCode);

        await context.GoToAsync<InputTestController>(controller => controller.NumericFields());

        var wholeNumbers = new[] { 0, 4, 8, 15, 16, 23, 42, 100 };
        var byWholeNumber = By.Id("test-whole-number");

        foreach (var wholeNumber in wholeNumbers)
        {
            var value = wholeNumber.ToString(culture);
            await context.ClickAndFillInWithRetriesAsync(byWholeNumber, value);
            context.Get(byWholeNumber).GetValue().ShouldBe(value);
        }

        var fractions = new[] { 0, 0.1, 0.01, 0.99, 1.41, 2.71, 3.14, 10.01, 99.99 };
        var byFraction = By.Id("test-fraction");

        foreach (var fraction in fractions)
        {
            var value = fraction.ToString(culture);
            await context.ClickAndFillInWithRetriesAsync(byFraction, value);
            context.Get(byFraction).GetValue().ShouldBe(value);
        }
    }
}

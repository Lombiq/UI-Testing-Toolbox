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
    public static Task FillingNumericFieldShouldWorkAsync(UITestBase fixture) => fixture
        .AddTest(async context =>
        {
            await context.GoToAsync<InputTestController>(controller => controller.NumericFields());

            var wholeNumbers = new[] { 0, 4, 8, 15, 16, 23, 42, 100 };
            var byWholeNumber = By.Id("test-whole-number");

            foreach (var wholeNumber in wholeNumbers)
            {
                var value = wholeNumber.ToTechnicalString();
                await context.ClickAndFillInWithRetriesAsync(byWholeNumber, value);
                context.Get(byWholeNumber).GetValue().ShouldBe(value);
            }

            var fractions = new[] { 0.1, 0.01, 0.99, 1.41, 2.71, 3.14, 10.01, 99.99 };
            var byFraction = By.Id("test-fraction");

            foreach (var number in fractions.Concat(wholeNumbers.Select(number => 1.0 * number)))
            {
                var value = number.ToTechnicalString();
                await context.ClickAndFillInWithRetriesAsync(byFraction, value);
                context.Get(byFraction).GetValue().ShouldBe(value);
            }
        })
        .RunAsync();
}

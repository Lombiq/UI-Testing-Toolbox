using Atata;
using Lombiq.HelpfulLibraries.OrchardCore.Mvc;
using Lombiq.Tests.UI.Extensions;
using Lombiq.Tests.UI.Shortcuts.Controllers;
using OpenQA.Selenium;
using Shouldly;
using System.Diagnostics.CodeAnalysis;

namespace Lombiq.Tests.UI.Tests.UI.TestCases;

/// <summary>
/// Contains test cases related to browser automation and user input. Such as clicking or typing into an input field.
/// </summary>
public static class InputTestCases
{
    /// <summary>
    /// Tests correct behavior when interacting with <c>&lt;input type="number"&gt;</c> fields. This test requires
    /// <c>Lombiq.Tests.UI.Shortcuts</c> to be enabled. This is related to <see
    /// href="https://github.com/Lombiq/UI-Testing-Toolbox/issues/628"/>, where it was established, that inputting
    /// fraction values into a numeric field under Chrome can break.
    /// </summary>
    [SuppressMessage("Performance", "CA1861:Avoid constant arrays as arguments", Justification = "Not applicable in a UI test.")]
    public static Task FillingNumericFieldShouldWorkAsync(UITestBase fixture) => fixture
        .AddTest(async context =>
        {
            async Task SetAndValidateAsync(By by, IConvertible number)
            {
                var value = number.ToTechnicalString().ShouldNotBeNull();
                await context.ClickAndFillInWithRetriesAsync(by, value);

                context.DoWithRetriesOrFail(() => context.Get(by).GetValue() == value);
            }

            await context.GoToAsync<InputTestController>(controller => controller.NumericFields());

            var wholeNumbers = new[] { 0, 4, 8, 15, 16, 23, 42, 100 };
            var byWholeNumber = By.Id("test-whole-number");

            foreach (var number in wholeNumbers)
            {
                await SetAndValidateAsync(byWholeNumber, number);
            }

            var fractions = new[] { 0.1, 0.01, 0.99, 1.41, 2.71, 3.14, 10.01, 99.99 };
            var byFraction = By.Id("test-fraction");

            foreach (var number in fractions.Concat(wholeNumbers.Select(number => 1.0 * number)))
            {
                await SetAndValidateAsync(byFraction, number);
            }
        })
        .RunAsync();
}

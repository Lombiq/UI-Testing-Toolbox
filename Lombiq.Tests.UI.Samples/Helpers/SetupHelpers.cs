using Atata;
using Lombiq.Tests.UI.Constants;
using Lombiq.Tests.UI.Extensions;
using Lombiq.Tests.UI.Models;
using Lombiq.Tests.UI.Services;
using OpenQA.Selenium;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Lombiq.Tests.UI.Samples.Helpers;

// Some logic to run the Orchard setup is here.
public static class SetupHelpers
{
    // Specifying the recipe used for setup (it's in a const since we'll use it later too). Note how we use a recipe
    // just for UI testing. This is recommended so you can do some testing-specific configuration. And if you put it
    // into your web project (because you can also add recipes to test projects, like this one also has one) then you
    // can also use try it out during development.

    // Check it out if you're interested: It's in the Lombiq.OSOCE.Web project if you're now looking at the Lombiq's
    // Open-Source Orchard Core Extensions solution, or under
    // https://github.com/Lombiq/Open-Source-Orchard-Core-Extensions/blob/dev/src/Lombiq.OSOCE.Web/Recipes/Lombiq.OSOCE.Tests.recipe.json
    // otherwise. Notably, it turns off CDN usage and configures culture settings to make test execution consistent
    // regardless of the host settings. If you use a setup recipe for local development then you can execute that from
    // this test recipe too.
    public const string RecipeId = "Lombiq.OSOCE.Tests";

    // Because we pass this method to UITestBase.ExecuteTestAfterSetupAsync() by reference, it can't have optional
    // parameters. These shortcut methods are necessary so .NET can identify which setup method is used. An alternative
    // to this approach is setting the configuration.SetupConfiguration.SetupOperationIdentifierCalculator property.
    public static Task<Uri> RunSetupAsync(UITestContext context) =>
        RunSetupAsync(context, RecipeId);

    public static async Task<Uri> RunSetupAsync(UITestContext context, string recipeId)
    {
        // Running the setup. OrchardCoreSetupParameters will initialize some basic settings from the context. Note: if
        // your setup is very simple, you can skip the SetupHelpers and put context.GoToSetupAndSetupOrchardCoreAsync()
        // directly into the UseSetup() call in the constructor of your test base class.
        var homepageUri = await context.GoToSetupAndSetupOrchardCoreAsync(
            new OrchardCoreSetupParameters(context)
            {
                SiteName = "Lombiq's OSOCE - UI Testing",
                RecipeId = recipeId,
                // A table prefix is not really needed but this way we also check whether we've written any SQL that
                // doesn't support prefixes.
                TablePrefix = "OSOCE",
                // Where else would we be?!
                SiteTimeZoneValue = "Europe/Budapest",
            });

        // Here we make sure that the setup actually finished and we're on the homepage where the menu is visible.
        // Without this, a failing setup may only surface much later when an assertion in a test fails. Failing here
        // quickly also allows to the UI Testing Toolbox not to run all the other tests (since without a working setup
        // that would be pointless). Check out OrchardCoreSetupConfiguration.FastFailSetup if you're interested how that
        // works.
        AssertSetupSuccessful(context);

        return homepageUri;
    }

    // Just a convenience method.
    public static async Task RunSetupAndSignInDirectlyAsync(UITestContext context, string userName = DefaultUser.UserName)
    {
        await RunSetupAsync(context);
        await context.SignInDirectlyAsync(userName);
    }

    // When using the Auto Setup feature (https://docs.orchardcore.net/en/latest/docs/reference/modules/AutoSetup/) you
    // don't need to run the setup like RunSetup() above. Instead, substitute the setup operation with one that just
    // opens the app and checks if the setup was successful, like you can see here.

    // Do note that this way you can't really use a different recipe for testing (that can, in addition to the dev
    // recipe, contain testing-specific content and configuration). So it's still better to not use Auto Setup for test
    // execution even if you use it for development: To achieve this, in your web app's Startup class you can only
    // conditionally run AddSetupFeatures("OrchardCore.AutoSetup"), based on IConfiguration.IsUITesting().
    public static async Task<Uri> RunAutoSetupAsync(UITestContext context)
    {
        await context.GoToHomePageAsync();
        AssertSetupSuccessful(context);
        return context.GetCurrentUri();
    }

    private static void AssertSetupSuccessful(UITestContext context)
    {
        try
        {
            context.Exists(By.Id("navbar"));
        }
        catch (NoSuchElementException exception)
        {
            var validationErrors = context.GetAll(By.ClassName("field-validation-error"));

            if (validationErrors.Count == 0) throw;

            var errors = "\n- " + validationErrors.Select(element => element.GetTextTrimmed()).Join("\n- ");
            throw new AssertionException($"Setup has failed with the following validation errors:{errors}", exception);
        }
    }
}

// Phew, that was a lot of configuration! (And we have just scratched the surface!) Let's see some actual tests.
// NEXT STATION: Tests/BasicTests.cs

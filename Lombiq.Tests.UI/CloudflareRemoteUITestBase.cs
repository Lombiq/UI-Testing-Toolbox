using Lombiq.Tests.UI.Exceptions;
using Lombiq.Tests.UI.Extensions;
using Lombiq.Tests.UI.Helpers;
using Lombiq.Tests.UI.Services;
using Lombiq.Tests.UI.Services.GitHub;
using System.Diagnostics.CodeAnalysis;
using System.Threading.Tasks;
using Xunit;

namespace Lombiq.Tests.UI;

/// <summary>
/// Base class for UI tests that run on a remote (i.e. not locally running) app behind Cloudflare. Gets around
/// Cloudflare rejecting automated requests.
/// </summary>
public abstract class CloudflareRemoteUITestBase : RemoteUITestBase
{
    private const string CloudflareErrorPageDetectionCss =
        "#cf-error-details .code-label, #cf-browser-status, #cf-cloudflare-status, #cf-host-status";
    private const string CloudflareErrorPageDetectionJavaScript =
        $"""return document.querySelectorAll("{CloudflareErrorPageDetectionCss}").length == 4""";

    /// <summary>
    /// Gets the Cloudflare account's ID, necessary for Cloudflare API calls. Note that due to how the IP Access Rule
    /// management works, you may only have tests for apps behind a single Cloudflare account in a given test project.
    /// </summary>
    /// <remarks>
    /// <para>
    /// You can look up your Cloudflare account's ID from the Cloudflare dashboard following the <see
    /// href="https://developers.cloudflare.com/fundamentals/setup/find-account-and-zone-ids/">Cloudflare
    /// documentation</see>.
    /// </para>
    /// </remarks>
    protected abstract string CloudflareAccountId { get; }

    /// <summary>
    /// Gets the Cloudflare API token to use for setting up IP Access Rules, so the machine running the tests won't get
    /// its requests rejected.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Create an API token following the <see
    /// ref="https://developers.cloudflare.com/fundamentals/api/get-started/create-token/">Cloudflare
    /// documentation</see>. It only has to have the account-level Account Firewall Access Rules permission with Edit
    /// rights.
    /// </para>
    /// <para>
    /// You can configure the API token by overriding this property in your test class and setting it from any custom
    /// environment value, or by setting the default <c>Lombiq_Tests_UI__CloudflareApiToken</c> environment variable. We
    /// don't recommend hard-coding the token.
    /// </para>
    /// </remarks>
    protected virtual string? CloudflareApiToken => TestConfigurationManager.GetConfiguration("CloudflareApiToken");

    protected CloudflareRemoteUITestBase(ITestOutputHelper testOutputHelper)
        : base(testOutputHelper) =>
        AddConfiguration(configuration =>
        {
            // Cloudflare's e-mail address obfuscating feature creates invalid iframes.
            configuration.HtmlValidationConfiguration.WithRelativeConfigPath("PermitNoTitleIframes.htmlvalidate.json");

            // Insert this handler at the very start, to detect of the Cloudflare site is inaccessible. Otherwise, we
            // get misleading errors, such as an Axe error because Cloudflare's third party error page doesn't satisfy
            // our accessibility configuration.
            configuration.Events.AfterPageChange = OnAssertCloudflareErrorPageAsync + configuration.Events.AfterPageChange;

            // This is a workaround just for local testing. Needed because Cloudflare's flood protection causes images
            // to fail to load on longer tests.
            if (!GitHubHelper.IsGitHubEnvironment)
            {
                configuration.ResponseLogFilters["Ignore 'too many requests' HTTP error"] =
                    args => args.Response.Status != 429;
            }
        });

    [SuppressMessage(
        "AsyncUsage",
        "AsyncFixer01:Unnecessary async/await usage",
        Justification = "Explicit awaits are necessary here, to reliably access the stack trace, as needed by the UITestManifest.")]
    [SuppressMessage("Style", "IDE0200:Remove unnecessary lambda expression", Justification = "Same.")]
    public override Task RunAsync()
    {
        if (string.IsNullOrEmpty(CloudflareApiToken))
        {
            _testOutputHelper.WriteLineTimestampedAndDebug(
                "No Cloudflare API token is set, thus skipping the IP Access Rule setup. Note that Cloudflare might " +
                "reject automated requests with HTTP 403s.");

            return base.RunAsync();
        }

        return CloudflareHelper.ExecuteWrappedInIpAccessRuleManagementAsync(
            async () => await base.RunAsync(),
            CloudflareAccountId,
            CloudflareApiToken,
            _testOutputHelper,
            TestContext.Current.CancellationToken);
    }

    private Task OnAssertCloudflareErrorPageAsync(UITestContext context)
    {
        // Using JavaScript is much faster
        var isCloudflareErrorPage = context.ExecuteScript(CloudflareErrorPageDetectionJavaScript);
        if (isCloudflareErrorPage is true)
        {
            throw new PageChangeAssertionException(
                $"Cloudflare error page \"{context.Driver.Title}\" encountered. Check the \"PageSource.mhtml\" file " +
                "in the test dump for more details.");
        }

        return Task.CompletedTask;
    }
}

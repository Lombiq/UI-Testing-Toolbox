using OpenQA.Selenium;
using System;
using System.Collections.ObjectModel;
using System.Threading.Tasks;

namespace Lombiq.Tests.UI.Services;

public sealed class NullDriver : IWebDriver
{
    public static NullDriver Instance { get; } = new();

    public string Url { get; set; } = "about:blank";
    public string Title => nameof(NullDriver);
    public string PageSource => string.Empty;
    public string CurrentWindowHandle => string.Empty;
    public ReadOnlyCollection<string> WindowHandles => [];

    private NullDriver() { }

    // Seems to be a mistake in the parent type, because it is possible to get null if the element is not found.
    public IWebElement FindElement(By by) => null!;
    public ReadOnlyCollection<IWebElement> FindElements(By by) => [];

    public void Close() { }
    public void Quit() { }

    public IOptions Manage() => throw new NotSupportedException();
    public INavigation Navigate() => throw new NotSupportedException();
    public ITargetLocator SwitchTo() => throw new NotSupportedException();

    public void Dispose() { }
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

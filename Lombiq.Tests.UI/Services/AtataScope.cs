using Atata;
using OpenQA.Selenium;
using System;

namespace Lombiq.Tests.UI.Services;

/// <summary>
/// A representation of a scope wrapping an Atata-driven UI test. <see cref="AtataScope"/> is created in the beginning
/// of a UI test, provides services for the test, and is disposed when the test finishes.
/// </summary>
public sealed class AtataScope : IDisposable
{
    private Uri _baseUri;

    public AtataContext AtataContext { get; }

    public WebDriverSession DriverSession =>
        AtataContext?.Sessions?.GetOrNull<WebDriverSession>();

    public IWebDriver Driver
    {
        get
        {
            var driver = DriverSession?.Driver;
            IsBrowserRunning = driver != null;
            return driver;
        }
    }

    public bool IsBrowserRunning { get; private set; }

    public Uri BaseUri
    {
        get =>
            _baseUri;

        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (!value.IsAbsoluteUri)
            {
                throw new InvalidOperationException($"The {nameof(BaseUri)} value should be an absolute URI.");
            }

            _baseUri = value;

            if (DriverSession is { } session)
            {
                session.BaseUrl = value.AbsoluteUri;
            }
        }
    }

    public AtataScope(AtataContext atataContext, Uri baseUri)
    {
        AtataContext = atataContext;
        BaseUri = baseUri;
    }

    /// <summary>
    /// Sets <see cref="AtataContext.Current"/> to the value of <see cref="AtataContext"/>.
    /// </summary>
    public void SetContextAsCurrent() => AtataContext.Current = AtataContext;

    public void Dispose()
    {
        try
        {
            AtataContext.Dispose();
        }
        catch (NullReferenceException)
        {
            // The dispose can throw an NRE sometimes, but we can't do anything about it.
        }
    }
}

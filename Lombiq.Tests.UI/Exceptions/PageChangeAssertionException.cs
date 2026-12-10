using Lombiq.Tests.UI.Extensions;
using Lombiq.Tests.UI.Services;
using System;

namespace Lombiq.Tests.UI.Exceptions;

public class PageChangeAssertionException : Exception, IAssertionException
{
    public Uri? Address { get; }
    public string Title { get; } = string.Empty;

    public PageChangeAssertionException(
        UITestContext context,
        Exception innerException)
        : base(
            $"An assertion during the page change event has failed on page {context.GetPageTitleAndAddress()}.",
            innerException)
    {
        Address = context.GetCurrentUri();
        Title = context.Driver?.Title ?? string.Empty;
    }

    public PageChangeAssertionException()
    {
    }

    public PageChangeAssertionException(string message)
        : base(message)
    {
    }

    public PageChangeAssertionException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

using AngleSharp.Text;
using Atata;
using Lombiq.Tests.UI.Helpers;
using Lombiq.Tests.UI.Services;
using OpenQA.Selenium;
using Shouldly;
using System;
using System.Globalization;
using System.Text.Json;
using System.Threading.Tasks;

// Using the Atata namespace because that'll surely be among the using declarations of the test. OpenQA.Selenium not
// necessarily.
namespace Lombiq.Tests.UI.Extensions;

public static class FormUITestContextExtensions
{
    public static readonly By SubmitButtonBy = By.XPath("//button[@type='submit' and not(ancestor::form[@action='/Users/LogOff'])]");

    public static async Task ClickAndFillInWithRetriesAsync(
        this UITestContext context,
        By by,
        string text,
        TimeSpan? timeout = null,
        TimeSpan? interval = null)
    {
        await context.ClickReliablyOnAsync(by);
        await context.FillInWithRetriesAsync(by, text, timeout, interval);
    }

    public static Task ClickAndFillInWithRetriesUntilNotBlankAsync(
        this UITestContext context,
        By by,
        string text,
        TimeSpan? timeout = null,
        TimeSpan? interval = null)
    {
        context.Get(by).Click();
        return context.FillInWithRetriesUntilNotBlankAsync(by, text, timeout, interval);
    }

    public static async Task ClickAndFillInWithRetriesIfNotNullOrEmptyAsync(
        this UITestContext context,
        By by,
        string text,
        TimeSpan? timeout = null,
        TimeSpan? interval = null)
    {
        if (!string.IsNullOrEmpty(text)) await ClickAndFillInWithRetriesAsync(context, by, text, timeout, interval);
    }

    public static Task ClickAndFillInTrumbowygEditorWithRetriesAsync(
        this UITestContext context,
        By by,
        string text,
        string? expectedHtml = null,
        TimeSpan? timeout = null,
        TimeSpan? interval = null)
    {
        var editorBy = by.Then(By.CssSelector(".trumbowyg-box > .trumbowyg-editor"));
        context.Get(editorBy).Click();

        expectedHtml ??= $"<p>{text}</p>";

        return context.ExecuteLoggedAsync(
            nameof(ClickAndFillInTrumbowygEditorWithRetriesAsync),
            $"{editorBy} - \"{text}\"",
            () => context.RetryIfStaleOrFailAsync(
                () =>
                {
                    TryFillElement(context, editorBy, text);

                    return Task.FromResult(context
                        .Get(by.Then(By.ClassName("trumbowyg-textarea")).OfAnyVisibility())
                        .GetValue() == expectedHtml);
                },
                timeout,
                interval,
                _ => $"Couldn't fill in the Trumbowyg editor {by} with the text \"{text}\" or it " +
                    $"didn't match the expected HTML \"{expectedHtml}\"."));
    }

    public static async Task ClickAndFillInWithScriptAsync(
        this UITestContext context,
        By by,
        string text,
        TimeSpan? timeout = null,
        TimeSpan? interval = null)
    {
        await context.ClickOnWithScriptAsync(by);
        context.FillInWithScript(by, text);
    }

    /// <summary>
    /// Uses JavaScript to reinitialize the given field's EasyMDE instance and then access the internal CodeMirror
    /// editor to programmatically change the value. This is necessary, because otherwise the editor doesn't expose the
    /// CodeMirror library globally for editing the existing instance and this editor can't be filled using regular
    /// Selenium interactions either.
    /// </summary>
    public static void SetMarkdownEasyMdeWysiwygEditor(this UITestContext context, string id, string text)
    {
        var script = $@"
            /* First get rid of the existing editor instance. */
            document.querySelector('#{id} + .EasyMDEContainer').remove();
            /* Create a new one using the same call found in OC's MarkdownBodyPart-Wysiwyg.Edit.cshtml */
            var mde = new EasyMDE({{
                element: document.getElementById('{id}'),
                forceSync: true,
                toolbar: mdeToolbar,
                autoDownloadFontAwesome: false,
            }});
            /* Finally set the value programmatically. */
            mde.codemirror.setValue({JsonSerializer.Serialize(text)});";

        context.ExecuteScript(script);
    }

    /// <summary>
    /// Fills the <paramref name="editorId"/>-matching Monaco editor with the given <paramref name="text"/> by using JavaScript.
    /// </summary>
    public static void FillInMonacoEditor(
        this UITestContext context,
        string editorId,
        string text)
    {
        WaitForMonacoEditor(context, editorId);

        var script = $@"
            monaco.editor.getEditors().find((element) =>
                element.getContainerDomNode().id == {JsonSerializer.Serialize(editorId)}).setValue({JsonSerializer.Serialize(text)});";

        context.ExecuteScript(script);
    }

    /// <summary>
    /// Returns the current text of the <paramref name="editorId"/>-matching Monaco editor by using JavaScript.
    /// </summary>
    public static string GetMonacoEditorText(
        this UITestContext context,
        string editorId)
    {
        WaitForMonacoEditor(context, editorId);

        var script = $@"
            return monaco.editor.getEditors().find((element) =>
                element.getContainerDomNode().id == {JsonSerializer.Serialize(editorId)}).getValue();";

        return context.ExecuteScript(script) as string ?? string.Empty;
    }

    public static void ClickAndClear(this UITestContext context, By by) =>
        context.ExecuteLogged(
            nameof(ClickAndClear),
            by,
            () =>
            {
                var element = context.Get(by);
                element.Click();
                element.Clear();
            });

    /// <summary>
    /// Fills a form field with the given text, and retries if the value doesn't stick.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Use <see cref="FillInWithRetriesUntilNotBlankAsync"/> instead if the field will contain a string different than
    /// what's written to it, e.g. when it applies some formatting to numbers.
    /// </para>
    /// <para>
    /// Even when the element is absolutely, positively there (Atata's Get() succeeds), Displayed == Enabled == true,
    /// sometimes filling form fields still fails. Go figure...
    /// </para>
    /// </remarks>
    public static Task FillInWithRetriesAsync(
        this UITestContext context,
        By by,
        string? text,
        TimeSpan? timeout = null,
        TimeSpan? interval = null)
    {
        text ??= string.Empty;
        return context.ExecuteLoggedAsync(
            nameof(FillInWithRetriesAsync),
            $"{by} - \"{text}\"",
            () => context.RetryIfStaleOrFailAsync(
                () =>
                {
                    var element = TryFillElement(context, by, text);
                    var value = element.GetValue();
                    return Task.FromResult(
                        element.TagName == "input" &&
                        element.GetAttribute("type") == "number" &&
                        decimal.TryParse(text, CultureInfo.InvariantCulture, out var expectedNumber)
                            ? decimal.TryParse(value, CultureInfo.InvariantCulture, out var actualNumber) &&
                                expectedNumber == actualNumber
                            : value == text);
                },
                timeout,
                interval,
                _ => $"Couldn't fill in the editor {by} with the text \"{text}\"."));
    }

    /// <summary>
    /// Fills a form field with the given text, and retries if the field is left blank (but doesn't check the value).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Use this instead of <see cref="FillInWithRetriesAsync"/> if the field will contain a string different than
    /// what's written to it, e.g. when it applies some formatting to numbers.
    /// </para>
    /// <para>
    /// Even when the element is absolutely, positively there (Atata's Get() succeeds), Displayed == Enabled == true,
    /// sometimes filling form fields still fails. Go figure...
    /// </para>
    /// </remarks>
    public static Task FillInWithRetriesUntilNotBlankAsync(
        this UITestContext context,
        By by,
        string text,
        TimeSpan? timeout = null,
        TimeSpan? interval = null) =>
        context.ExecuteLoggedAsync(
            nameof(FillInWithRetriesUntilNotBlankAsync),
            $"{by} - \"{text}\"",
            () => context.RetryIfStaleOrFailAsync(
                () => Task.FromResult(!string.IsNullOrEmpty(TryFillElement(context, by, text).GetValue())),
                timeout,
                interval,
                _ => $"Couldn't fill in the editor {by} with the text \"{text}\" or the final result is blank."));

    /// <summary>
    /// Fills a CodeMirror editor with the given text, and retries if the value doesn't stick.
    /// </summary>
    public static Task FillInCodeMirrorEditorWithRetriesAsync(
        this UITestContext context,
        By by,
        string text,
        TimeSpan? timeout = null,
        TimeSpan? interval = null) =>
        context.ExecuteLoggedAsync(
        nameof(FillInCodeMirrorEditorWithRetriesAsync),
        $"{by} - \"{text}\"",
        () => context.RetryIfStaleOrFailAsync(
            () =>
            {
                // Approach taken from https://stackoverflow.com/a/57621266/220230.

                // Getting CodeMirror element.
                var codeMirrorEditor = context.Get(by);

                // Clicking the first line of code inside CodeMirror to bring it in focus.
                codeMirrorEditor.Get(By.ClassName("CodeMirror-line")).ShouldNotBeNull().Click();

                // Sending keystrokes to textarea once CodeMirror is in focus.
                codeMirrorEditor.GetTextAreaOfAnyVisibility().SendKeys(text);

                return Task.FromResult(codeMirrorEditor.GetTextAreaOfAnyVisibility().GetValue() == text);
            },
            timeout,
            interval,
            _ => $"Couldn't fill in the CodeMirror editor {by} with the text \"{text}\"."));

    private static IWebElement GetTextAreaOfAnyVisibility(this IWebElement element) =>
        element.Get(By.CssSelector("textarea").OfAnyVisibility()).ShouldNotBeNull();

    /// <summary>
    /// Fills a form field with the given text using JavaScript.
    /// </summary>
    public static void FillInWithScript(this UITestContext context, By by, string text) =>
        context.ExecuteLogged(
            nameof(FillInWithScript),
            $"{by} - \"{text}\"",
            () => context.ExecuteScript("arguments[0].value = arguments[1];", context.Get(by), text));

    /// <summary>
    /// Returns a value indicating whether the checkbox of <paramref name="by"/> is checked or not.
    /// </summary>
    public static bool IsElementChecked(this UITestContext context, By by) =>
        context.Get(by.OfAnyVisibility()).GetDomProperty("checked") == bool.TrueString;

    public static async Task SetCheckboxValueAsync(this UITestContext context, By by, bool isChecked = true)
    {
        by = by.OfAnyVisibility();
        var element = context.Get(by);
        var currentValue = element.GetDomProperty("checked") == bool.TrueString;
        if (currentValue != isChecked) await element.ClickReliablyAsync(context, by);
    }

    public static int GetIntValue(this UITestContext context, By by) =>
        context.Get(by).GetAttribute("value").ToInteger(0);

    /// <summary>
    /// Returns the title text of the currently selected tab. To avoid race conditions after page load, if the value is
    /// <paramref name="defaultTitle"/> it will retry within <paramref name="timeout"/>.
    /// </summary>
    public static async Task<string> GetSelectedTabTextAsync(
        this UITestContext context,
        string defaultTitle = "Content",
        TimeSpan? timeout = null,
        TimeSpan? interval = null)
    {
        var title = defaultTitle;

        await context.DoWithRetriesOrFailAsync(
            () =>
            {
                title = context.GetText(By.CssSelector(".nav-item.nav-link.active"));
                return Task.FromResult(title != defaultTitle);
            },
            timeout,
            interval,
            getCustomMessage: _ => "Couldn't get the selected tab text within the time limit.");

        return title;
    }

    public static async Task SetDropdownByValueAsync(this UITestContext context, By selectBy, string value)
    {
        await context.ClickReliablyOnAsync(selectBy);
        context.Get(selectBy).Get(By.CssSelector($"option[value = '{value}']"))!.Click();
    }

    public static Task SetDropdownAsync<T>(this UITestContext context, string selectId, T value)
        where T : Enum
    {
        var number = (int)(object)value;
        return context.SetDropdownByValueAsync(By.Id(selectId), number.ToTechnicalString());
    }

    public static Task SetDropdownByTextAsync(this UITestContext context, string selectId, string value) =>
        SetDropdownByTextAsync(context, By.Id(selectId), value);

    public static async Task SetDropdownByTextAsync(this UITestContext context, By selectBy, string value)
    {
        await context.ClickReliablyOnAsync(selectBy);
        context.Get(selectBy).Get(ByHelper.TextContains(value, "option"))!.Click();
    }

    /// <summary>
    /// Sets the value of the date picker via JavaScript and then raises the <c>change</c> event.
    /// </summary>
    public static void SetDatePicker(this UITestContext context, string id, DateTime value) =>
        context.ExecuteScript(
            string.Create(CultureInfo.InvariantCulture, $"document.getElementById('{id}').value = '{value:yyyy-MM-dd}';") +
            $"document.getElementById('{id}').dispatchEvent(new Event('change'));");

    public static DateTime? GetDatePicker(this UITestContext context, string id) =>
        context.Get(By.Id(id)).GetAttribute("value") is { } value
            ? DateTime.ParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture)
            : null;

    /// <summary>
    /// Finds the first submit button (excluding any "Log off" buttons) and clicks on it reliably.
    /// </summary>
    /// <param name="withJavaScript">When set to <see langword="true"/> it clicks the button with JavaScript.</param>
    public static Task ClickReliablyOnSubmitAsync(this UITestContext context, bool withJavaScript = false) =>
        ClickReliablyWithSeleniumOrJavascriptAsync(context, SubmitButtonBy, withJavaScript);

    /// <summary>
    /// Finds the first submit button with the provided <paramref name="label"/> and clicks on it reliably.
    /// </summary>
    /// <param name="label">The button is selected if it has this text.</param>
    /// <param name="withJavaScript">When set to <see langword="true"/> it clicks the button with JavaScript.</param>
    public static Task ClickReliablyOnSubmitAsync(this UITestContext context, string label, bool withJavaScript = false) =>
        ClickReliablyWithSeleniumOrJavascriptAsync(
            context,
            By.XPath($"//button[@type='submit' and normalize-space(.) = {JsonSerializer.Serialize(label)}]"),
            withJavaScript);

    private static Task ClickReliablyWithSeleniumOrJavascriptAsync(UITestContext context, By by, bool withJavascript) =>
        withJavascript
            ? context.ClickOnWithScriptAsync(by)
            : context.ClickReliablyOnAsync(by);

    /// <summary>
    /// Finds the "Add New" button.
    /// </summary>
    public static IWebElement GetAddNewButton(this UITestContext context) =>
        context.Get(ByHelper.ButtonText("Add New"));

    /// <summary>
    /// Opens the dropdown belonging to the "Add New" button. If <paramref name="byLocalMenuItem"/> is not <see
    /// langword="null"/> it will click on that element within the dropdown context as well.
    /// </summary>
    public static Task SelectAddNewDropdownAsync(this UITestContext context, By? byLocalMenuItem = null) =>
        context.SelectFromBootstrapDropdownReliablyAsync(GetAddNewButton(context), byLocalMenuItem);

    private static IWebElement TryFillElement(UITestContext context, By by, string text)
    {
        var element = context.Get(by.Unsafely());

        return context.Driver.TryFillElement(element, text);
    }

    private static void WaitForMonacoEditor(UITestContext context, string editorId) =>
        context.Get(By.CssSelector($"#{editorId} .monaco-editor"));
}

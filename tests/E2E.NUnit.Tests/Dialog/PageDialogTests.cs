// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using static E2E.NUnit.Tests.Helpers;

namespace E2E.NUnit.Tests.Dialog;

/// <summary>
/// <c>test.describe('page dialog')</c> of upstream's <c>apps/testbed/tests/dialog.e2e.ts</c> (Playwright's
/// <c>page-dialog.spec.ts</c>). <c>page.on('dialog')</c> is <c>WebContext.OnDialogAsync</c>. A dialog no handler answers is dismissed as
/// in Playwright, and e2e also fails the next step for it. Not ported, as upstream: should fire dialogclosed when dialog is accepted,
/// should fire dialogclosed when dialog is dismissed, should fire dialogclosed for auto-dismissed dialogs (no dialogclosed event),
/// should be able to close context with open alert (e2e answers every dialog). The <c>defaultValue()</c> assertions are dropped:
/// e2e dialogs have no default value.
/// </summary>
public sealed class PageDialogTests : PlaywrightTest
{
    [Test]
    public async Task Should_fire()
    {
        await WebContext.GotoAsync("/empty.html");
        DialogType? type = null;
        string? message = null;
        await WebContext.OnDialogAsync(async dialog =>
        {
            type = dialog.Type;
            message = dialog.Message;
            await dialog.AcceptAsync();
        });
        await WebContext.EvaluateAsync<object>("() => alert('yo')");
        Assert.That(type, Is.EqualTo(DialogType.Alert));
        Assert.That(message, Is.EqualTo("yo"));
    }

    [Test]
    public async Task Should_allow_accepting_prompts()
    {
        await WebContext.GotoAsync("/empty.html");
        DialogType? type = null;
        string? message = null;
        await WebContext.OnDialogAsync(async dialog =>
        {
            type = dialog.Type;
            message = dialog.Message;
            await dialog.AcceptAsync("answer!");
        });
        var result = await WebContext.EvaluateAsync<string>("() => prompt('question?', 'yes.')");
        Assert.That(type, Is.EqualTo(DialogType.Prompt));
        Assert.That(message, Is.EqualTo("question?"));
        Assert.That(result, Is.EqualTo("answer!"));
    }

    [Test]
    public async Task Should_dismiss_the_prompt()
    {
        await WebContext.GotoAsync("/empty.html");
        await WebContext.OnDialogAsync(dialog => dialog.DismissAsync());
        var result = await WebContext.EvaluateAsync<string>("() => prompt('question?')");
        Assert.That(result, Is.Null);
    }

    [Test]
    public async Task Should_accept_the_confirm_prompt()
    {
        await WebContext.GotoAsync("/empty.html");
        await WebContext.OnDialogAsync(async dialog =>
        {
            await dialog.AcceptAsync();
        });
        var result = await WebContext.EvaluateAsync<bool>("() => confirm('boolean?')");
        Assert.That(result, Is.True);
    }

    [Test]
    public async Task Should_dismiss_the_confirm_prompt()
    {
        await WebContext.GotoAsync("/empty.html");
        await WebContext.OnDialogAsync(async dialog =>
        {
            await dialog.DismissAsync();
        });
        var result = await WebContext.EvaluateAsync<bool>("() => confirm('boolean?')");
        Assert.That(result, Is.False);
    }

    [Test]
    public async Task Should_handle_multiple_alerts()
    {
        var seen = 0;
        await WebContext.OnDialogAsync(async dialog =>
        {
            Interlocked.Increment(ref seen);
            try
            {
                await dialog.AcceptAsync();
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Upstream: `.catch(() => {})`.
            }
        });
        await WebContext.GotoAsync(
            Content(
                """
                <p>Hello World</p>
                <script>
                  alert('Please dismiss this dialog');
                  alert('Please dismiss this dialog');
                  alert('Please dismiss this dialog');
                </script>
                """
            )
        );
        Assert.That(await WebContext.Locator("p").TextContentAsync(), Is.EqualTo("Hello World"));
        Assert.That(Volatile.Read(ref seen), Is.EqualTo(3));
    }

    [Test]
    public async Task Should_handle_multiple_confirms()
    {
        var seen = 0;
        await WebContext.OnDialogAsync(async dialog =>
        {
            Interlocked.Increment(ref seen);
            try
            {
                await dialog.AcceptAsync();
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Upstream: `.catch(() => {})`.
            }
        });
        await WebContext.GotoAsync(
            Content(
                """
                <p>Hello World</p>
                <script>
                  confirm('Please confirm me?');
                  confirm('Please confirm me?');
                  confirm('Please confirm me?');
                </script>
                """
            )
        );
        Assert.That(await WebContext.Locator("p").TextContentAsync(), Is.EqualTo("Hello World"));
        Assert.That(Volatile.Read(ref seen), Is.EqualTo(3));
    }

    [Test]
    public async Task Should_auto_dismiss_the_prompt_without_listeners()
    {
        await WebContext.GotoAsync("/empty.html");
        var result = await WebContext.EvaluateAsync<string>("() => prompt('question?')");
        Assert.That(result, Is.Null);
        var error = await Failure(() => WebContext.TitleAsync());
        Assert.That(error?.Message, Does.Contain("unhandled prompt dialog: question?"));
    }

    [Test]
    public async Task Should_auto_dismiss_the_alert_without_listeners()
    {
        await WebContext.GotoAsync(
            Content("""<div onclick="window.alert(123); window._clicked=true">Click me</div>""")
        );
        var error = await Failure(async () =>
        {
            await WebContext.Locator("div").TapAsync();
            await WebContext.TitleAsync();
        });
        Assert.That(error?.Message, Does.Contain("unhandled alert dialog: 123"));
        Assert.That(await WebContext.EvaluateAsync<bool>("window._clicked"), Is.True);
    }
}

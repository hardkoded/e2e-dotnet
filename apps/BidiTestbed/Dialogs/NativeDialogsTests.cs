// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using BidiTestbed.E2ETests.Fixtures;
using E2E.Engine;

namespace BidiTestbed.E2ETests.Dialogs;

/// <summary>Upstream's <c>describe('native dialogs')</c> of <c>apps/bidi-testbed/tests/dialogs.e2e.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Bidi")]
public sealed class NativeDialogsTests : TestbedTest
{
    // The test.beforeEach of the describe.
    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await Screen.NavigateAsync("/dialogs");
    }

    private sealed record Seen(DialogType Type, string Message, string DefaultValue);

    [Fact]
    public async Task Handles_alert_confirm_and_prompt_with_custom_handlers_and_defaultValue()
    {
        var seen = new List<Seen>();
        Func<E2E.Bidi.Dialog, Task> handler = async dialog =>
        {
            seen.Add(new Seen(dialog.Type, dialog.Message, dialog.DefaultValue));
            if (dialog.Type == DialogType.Prompt)
            {
                await dialog.AcceptAsync("neon-release");
            }
            else
            {
                await dialog.AcceptAsync();
            }
        };
        var stop = await BidiContext.OnDialogAsync(handler);

        try
        {
            var result = Screen.GetByRole("status", "Dialog result");

            await Screen.GetByRole("button", "Open alert").TapAsync();
            await Expect.That(result).ToHaveTextAsync("alert:closed");

            await Screen.GetByRole("button", "Open confirm").TapAsync();
            await Expect.That(result).ToHaveTextAsync("confirm:true");

            await Screen.GetByRole("button", "Open prompt").TapAsync();
            await Expect.That(result).ToHaveTextAsync("prompt:neon-release");

            await Screen.GetByRole("button", "Open chained dialogs").TapAsync();
            await Expect.That(result).ToHaveTextAsync("chain:true:neon-release");

            Assert.Equal(new Seen(DialogType.Alert, "BiDi alert message", ""), seen[0]);
            Assert.Equal(new Seen(DialogType.Confirm, "Proceed with BiDi action?", ""), seen[1]);
            Assert.Equal(new Seen(DialogType.Prompt, "Enter release codename:", "aurora"), seen[2]);
        }
        finally
        {
            await stop();
        }
    }

    [Fact]
    public async Task Supports_shorthand_handlers_newest_handler_precedence_and_unsubscribe()
    {
        var result = Screen.GetByRole("status", "Dialog result");

        var stopAccept = await BidiContext.OnDialogAsync(E2E.Bidi.DialogHandler.Accept);
        var stopDismiss = await BidiContext.OnDialogAsync(E2E.Bidi.DialogHandler.Dismiss);
        try
        {
            // Newest handler ('dismiss') takes precedence.
            await Screen.GetByRole("button", "Open confirm").TapAsync();
            await Expect.That(result).ToHaveTextAsync("confirm:false");

            await stopDismiss();

            // Previous handler ('accept') resumes once newer handler unsubscribes.
            await Screen.GetByRole("button", "Open confirm").TapAsync();
            await Expect.That(result).ToHaveTextAsync("confirm:true");

            await Screen.GetByRole("button", "Open delayed alert (120ms)").TapAsync();
            await Expect.That(result).ToHaveTextAsync("delayed:closed");
        }
        finally
        {
            await stopAccept();
        }
    }

    [Fact]
    public async Task Handles_beforeunload_when_armed_dismiss_stays_accept_navigates()
    {
        var seenTypes = new List<DialogType>();
        var shouldAccept = false;
        Func<E2E.Bidi.Dialog, Task> handler = async dialog =>
        {
            seenTypes.Add(dialog.Type);
            if (shouldAccept)
            {
                await dialog.AcceptAsync();
            }
            else
            {
                await dialog.DismissAsync();
            }
        };
        var stop = await BidiContext.OnDialogAsync(handler);

        try
        {
            await Screen.GetByRole("button", "Arm beforeunload").TapAsync();
            await Expect.That(Screen.GetByRole("status", "Dialog result")).ToHaveTextAsync("beforeunload:armed");

            await Screen.GetByRole("link", "Leave page").TapAsync();
            await Expect.Poll(() => seenTypes.Count).ToBeAsync(1);
            Assert.Equal(DialogType.BeforeUnload, seenTypes[0]);
            await BidiContext.Expect.ToHaveUrlAsync("/dialogs");

            shouldAccept = true;
            await Screen.GetByRole("link", "Leave page").TapAsync();
            await BidiContext.Expect.ToHaveUrlAsync("/navigation");
            Assert.Equal([DialogType.BeforeUnload, DialogType.BeforeUnload], seenTypes);
        }
        finally
        {
            await stop();
        }
    }

    [Fact]
    public async Task Reports_an_unhandled_dialog_on_the_following_step()
    {
        await Screen.GetByRole("button", "Open alert").TapAsync();
        var failure = await RefusedAsync(() => Screen.GetByRole("status", "Dialog result").TextContentAsync());
        Assert.Contains("unhandled alert dialog", failure.Message, StringComparison.Ordinal);
    }
}

// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Desktop;
using E2E.Engine;

namespace E2E.Desktop.Tests.Screens;

/// <summary>Ported from <c>describe('DesktopSurface: keys to a named window')</c> in upstream's <c>packages/desktop/tests/unit/screens.test.ts</c>.</summary>
public sealed class DesktopSurfaceKeysToANamedWindowTests : ScreensTestBase
{
    [Fact]
    public async Task Brings_a_named_window_that_is_not_the_key_window_forward_before_a_key_or_text_goes_to_it()
    {
        var (surface, fake, _, _) = await LaunchedApp([Main, Panel]);
        await surface.PressKeyAsync("Enter", OperationOn("102"));
        Assert.Equal(["raise 102", "press return in 102"], InputsOf(fake));
        // It is the key window now: the next key needs nothing brought forward.
        await surface.TypeTextAsync("ada", false, OperationOn("102"));
        Assert.Equal(["raise 102", "press return in 102", "type"], InputsOf(fake));
        Assert.Equal("102", ReadOf(fake));
    }

    [Fact]
    public async Task Types_into_a_named_window_only_once_it_is_the_key_window()
    {
        var (surface, fake, _, _) = await LaunchedApp([Main, Panel]);
        await surface.TypeTextAsync("ada", false, OperationOn("102"));
        Assert.Equal(["raise 102", "type"], InputsOf(fake));
        Assert.Equal("102", ReadOf(fake));
    }

    [Fact]
    public async Task Brings_the_window_of_a_control_forward_for_a_locator_press_that_names_it()
    {
        var (surface, fake, _, _) = await LaunchedApp([Main, Panel]);
        var username = (await surface.LocateAsync(TestId("username"), OperationOn("102")))[0];
        await surface.PerformAsync(username.Ref.Id, new LocatorAction.Press("Enter"), OperationOn("102"));
        Assert.Equal(["raise 102", "focus", "press return in 102"], InputsOf(fake));
    }

    [Fact]
    public async Task Sends_no_key_to_a_named_window_that_did_not_become_the_key_window()
    {
        var (surface, fake, _, _) = await LaunchedApp([Main, Panel], keepsKeyboard: true);
        const string Unmade = "did not become the app's key window.*nothing was sent";
        await Rejects(surface.PressKeyAsync("Enter", OperationOn("102")), "NOT_ACTIONABLE", Unmade);
        await Rejects(surface.TypeTextAsync("ada", false, OperationOn("102")), "NOT_ACTIONABLE", Unmade);
        var username = (await surface.LocateAsync(TestId("username"), OperationOn("102")))[0];
        await Rejects(
            surface.PerformAsync(username.Ref.Id, new LocatorAction.Press("Enter"), OperationOn("102")),
            "NOT_ACTIONABLE",
            Unmade
        );
        Assert.Equal(["raise 102", "raise 102", "raise 102"], InputsOf(fake));
    }

    [Fact]
    public async Task Reports_a_window_the_driver_could_not_bring_forward_and_sends_no_key()
    {
        var (surface, fake, _, scenario) = await LaunchedApp([Main, Panel]);
        fake.Rescript(
            new Scenario(scenario)
            {
                ["focusWindow"] =
                [
                    Failure("ACTION_FAILED", "not_delivered", "the window could not be brought forward"),
                ],
            }
        );
        await Rejects(
            surface.PressKeyAsync("Enter", OperationOn("102")),
            "NOT_ACTIONABLE",
            "could not be brought forward"
        );
        Assert.Empty(fake.Of("press"));
    }

    [Fact]
    public async Task Brings_nothing_forward_for_a_named_window_that_is_the_key_window_nor_for_a_call_that_names_none()
    {
        var (surface, fake, _, _) = await LaunchedApp([Main, Panel]);
        await surface.PressKeyAsync("Enter", OperationOn(OperationContext.FirstScreen));
        await surface.PressKeyAsync("Enter", OperationOn());
        Assert.Equal(["press return in 101", "press return in 101"], InputsOf(fake));
    }
}

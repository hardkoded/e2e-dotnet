// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Desktop;
using E2E.Engine;

namespace E2E.Desktop.Tests.Windows;

/// <summary>Ported from <c>describe('OpenWindows')</c> in upstream's <c>packages/desktop/tests/unit/windows.test.ts</c>.</summary>
public sealed class OpenWindowsTests
{
    private static readonly RawWindow Main = new()
    {
        Id = "101",
        Title = "Main",
        IsFocused = true,
    };

    private static readonly RawWindow Panel = new() { Id = "102", Title = "Panel" };

    /// <summary>The windows of an app, behind a screen a test locks. Upstream's <c>openWindows</c>.</summary>
    private static (ScreenState Screen, OpenWindows Open) OpenWindowsOf()
    {
        var screen = new ScreenState();
        return (screen, new OpenWindows(screen));
    }

    private static void Throws(Action resolve, string code, string? message = null, bool? retryable = null)
    {
        var thrown = Assert.ThrowsAny<E2EException>(resolve);
        Assert.Equal(code, thrown.Code);
        if (retryable is { } expected)
        {
            Assert.Equal(expected, Assert.IsType<EngineException>(thrown).Retryable);
        }

        if (message is not null)
        {
            Assert.Matches(message, thrown.Message);
        }
    }

    private static string Exactly(string text) => "^" + System.Text.RegularExpressions.Regex.Escape(text) + "$";

    [Fact]
    public void Takes_the_preferred_readable_window_of_the_first_listing_for_the_first_one_and_keeps_it()
    {
        var (_, open) = OpenWindowsOf();
        Assert.Null(open.FirstId);
        open.See([
            new RawWindow
            {
                Id = "50",
                System = true,
                IsFocused = true,
            },
            new RawWindow { Id = "60", Accessible = false },
            Panel,
            Main,
        ]);
        Assert.Equal("101", open.FirstId);
        open.See([Panel with { IsFocused = true }, Main with { IsFocused = false }]);
        Assert.Equal("101", open.FirstId);
    }

    [Fact]
    public void Takes_the_window_a_launch_showed_for_the_first_one_over_the_one_a_listing_took()
    {
        var (_, open) = OpenWindowsOf();
        open.See([Main, Panel]);
        open.Launched("102");
        Assert.Equal("102", open.FirstId);
    }

    [Fact]
    public void Orders_the_first_window_first_then_the_others_as_they_were_first_listed_by_id_within_one_listing()
    {
        var (_, open) = OpenWindowsOf();
        open.See([Main, new RawWindow { Id = "300" }, new RawWindow { Id = "200" }]);
        RawWindow[] later =
        [
            new() { Id = "150" },
            new() { Id = "300" },
            new() { Id = "60", Accessible = false },
            new() { Id = "200" },
            Main,
        ];
        open.See(later);
        Assert.Equal(["101", "200", "300", "150"], open.InOrder(later).Select(window => window.Id));
    }

    [Fact]
    public void Resolves_a_call_to_the_active_window_a_window_by_id_and_the_first_window()
    {
        var (_, open) = OpenWindowsOf();
        RawWindow[] listed = [Main, Panel];
        open.See(listed);
        Assert.Equal(CallWindow.Active, open.Resolve(null, listed));
        Assert.Equal(CallWindow.Window("102"), open.Resolve("102", listed));
        Assert.Equal(CallWindow.Window("101"), open.Resolve(OperationContext.FirstScreen, listed));
    }

    [Fact]
    public void Names_the_next_window_to_open_as_the_first_while_the_app_has_shown_none()
    {
        var (_, open) = OpenWindowsOf();
        Assert.Equal(CallWindow.PendingFirst, open.Resolve(OperationContext.FirstScreen, []));
        open.See([Panel]);
        Assert.Equal(CallWindow.Window("102"), open.Resolve(OperationContext.FirstScreen, [Panel]));
    }

    [Fact]
    public void Fails_a_call_that_names_a_window_the_listing_lacks()
    {
        var (_, open) = OpenWindowsOf();
        open.See([Main]);
        Throws(
            () => open.Resolve("102", [Main]),
            "ACTION_FAILED",
            Exactly("the screen has closed; context.screens() lists the open ones")
        );
    }

    [Fact]
    public void Keeps_the_first_window_closed_while_another_is_open_until_the_app_has_none()
    {
        var (_, open) = OpenWindowsOf();
        open.See([Main, Panel]);
        open.See([Panel]);
        Assert.Null(open.FirstId);
        Throws(
            () => open.Resolve(OperationContext.FirstScreen, [Panel]),
            "ACTION_FAILED",
            Exactly("the first screen, the one `screen` stays on, has closed; context.screens() lists the open ones")
        );
        open.See([]);
        Assert.Equal(CallWindow.PendingFirst, open.Resolve(OperationContext.FirstScreen, []));
        open.See([new RawWindow { Id = "103" }]);
        Assert.Equal("103", open.FirstId);
    }

    [Fact]
    public void Takes_the_next_window_for_the_first_once_the_first_closed_with_only_an_unreadable_window_left()
    {
        var (screen, open) = OpenWindowsOf();
        var helper = new RawWindow { Id = "60", Accessible = false };
        open.See([Main, helper]);
        open.See([helper]);
        Assert.Equal(CallWindow.PendingFirst, open.Resolve(OperationContext.FirstScreen, [helper]));
        open.See([helper, Panel]);
        Assert.Equal(CallWindow.Window("102"), open.Resolve(OperationContext.FirstScreen, [helper, Panel]));

        // A locked screen lists the windows as unreadable: the first stays closed while another was open beside it.
        var third = new RawWindow { Id = "103" };
        open.See([helper, Panel, third]);
        open.See([helper, third]);
        screen.IsLocked = true;
        open.See([helper, third with { Accessible = false }]);
        screen.IsLocked = false;
        Throws(() => open.Resolve(OperationContext.FirstScreen, [helper, third]), "ACTION_FAILED");
    }

    [Fact]
    public void Does_not_take_the_empty_listing_of_a_locked_screen_for_windows_that_closed()
    {
        var (screen, open) = OpenWindowsOf();
        open.See([Main, Panel]);
        screen.IsLocked = true;
        open.See([]);
        Assert.Equal("101", open.FirstId);
        foreach (var named in new[] { OperationContext.FirstScreen, "102" })
        {
            Throws(
                () => open.Resolve(named, []),
                "ENGINE_FAILURE",
                "screen is locked, so no window of Form",
                retryable: false
            );
        }

        // A call that names no screen is not the listing's to refuse.
        Assert.Equal(CallWindow.Active, open.Resolve(null, []));
        screen.IsLocked = false;
        open.See([Panel, Main]);
        Assert.Equal(["101", "102"], open.InOrder([Panel, Main]).Select(window => window.Id));
    }

    [Fact]
    public void Forgets_the_windows_after_a_reset()
    {
        var (_, open) = OpenWindowsOf();
        open.See([Main, Panel]);
        open.Reset();
        Assert.Null(open.FirstId);
        open.See([Panel]);
        Assert.Equal("102", open.FirstId);
    }

    /// <summary>The screen a test locks. Upstream's <c>screen</c> object of <c>openWindows</c>, which answers <c>locked</c> and <c>appName</c>.</summary>
    private sealed class ScreenState : IScreenLock
    {
        public bool IsLocked { get; set; }

        public bool Locked() => IsLocked;

        public string? AppName() => "Form";
    }
}

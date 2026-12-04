// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Electron.Tests.Support;
using E2E.Engine;
using Microsoft.Extensions.Time.Testing;
using WindowRegistry = E2E.Electron.Windows;

namespace E2E.Electron.Tests.Windows;

/// <summary>Ported from <c>describe('electron.window')</c> in upstream's <c>packages/electron/tests/unit/windows.test.ts</c>.</summary>
public sealed class ElectronWindowTests
{
    [Fact]
    public async Task Names_the_open_windows_when_a_window_turns_busy_as_the_lookup_ends()
    {
        // On a fake clock, so the last title read ends exactly at the operation's end.
        var time = new FakeTimeProvider();
        var windows = new WindowRegistry();
        var first = new FakePage(title: () => "Sign In");
        windows.Add(first.Page);
        var started = time.GetUtcNow();
        // Answers until the lookup's wait ends, then never: the last read starts there and runs to the operation's end.
        var second = new FakePage("file:///app/settings.html", () =>
            time.GetUtcNow() - started < TimeSpan.FromMilliseconds(900) ? "Preferences" : null
        );
        windows.Add(second.Page);
        var surface = new ElectronSurface(ElectronOptionsResolver.Resolve(null))
        {
            FindWindowHook = (which, operation) =>
                windows.FindAsync(which, _ => Task.FromResult<string?>(null), operation, time),
        };
        var electron = new Electron(surface, () => null, TimeSpan.FromSeconds(5));
        var missed = electron.WindowAsync(new WindowMatcher { Title = "Settings" }, TimeSpan.FromMilliseconds(1000));
        // Real time between ticks lets each timer's continuations finish before the clock moves on.
        for (var tick = 0; tick < 5000 && !missed.IsCompleted; tick++)
        {
            time.Advance(TimeSpan.FromMilliseconds(1));
            await Task.Delay(1);
        }

        var error = await Assert.ThrowsAnyAsync<Exception>(() => missed);
        Assert.Contains("no window matches title Settings; open: \"Sign In\", \"\"", error.Message);
    }
}

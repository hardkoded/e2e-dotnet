// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.MobileExperimental;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Tests.Helpers;
using static E2E.MobileExperimental.Tests.EngineObservation.EngineObservationHelpers;

namespace E2E.MobileExperimental.Tests.EngineObservation;

/// <summary>Upstream's <c>describe('a screen the driver cannot read yet')</c> of <c>engine-observation.test.ts</c>.</summary>
public sealed class AScreenTheDriverCannotReadYetTests : HarnessTestBase
{
    private static async Task<EngineSnapshot> Observe(Harness h, ObserveOptions? options = null) =>
        await h.Handle.Observe!(options ?? new ObserveOptions(), Harness.Operation());

    [Fact]
    public async Task Fails_a_locate_as_retryable_while_the_screen_is_unreadable_so_polling_waits_but_fails_observe_and_other_snapshot_errors()
    {
        var h = NewHarness(new HarnessOptions { Platform = Platform.Android });
        await h.OpenHandleAsync();
        h.Fake.Respond("snapshot", () => throw FakeDriver.Unreadable());
        var locateError = await Assert.ThrowsAsync<EngineException>(() => LocateNodes(h, TextQuery("About")));
        Assert.Equal("NODE_STALE", locateError.Code);
        Assert.True(locateError.Retryable);
        Assert.Contains("no content to read yet", locateError.Message, StringComparison.Ordinal);
        var observeError = await Assert.ThrowsAsync<EngineException>(() => Observe(h));
        Assert.Equal("ENGINE_FAILURE", observeError.Code);

        h.Fake.Respond("snapshot", () => ScreenHelpers.SettingsSnapshot);
        Assert.Single(await LocateNodes(h, TextQuery("About")));

        h.Fake.Respond("snapshot", () => new ScreenFixture { Nodes = [] });
        Assert.Empty(await LocateNodes(h, TextQuery("About")));

        h.Fake.Respond("snapshot", () => throw new Refusal(DriverErrorCode.EngineFailure, "adb went away"));
        var otherError = await Assert.ThrowsAsync<EngineException>(() => LocateNodes(h, TextQuery("About")));
        Assert.Equal("ENGINE_FAILURE", otherError.Code);
    }

    [Fact]
    public async Task Does_not_take_an_unreadable_screen_for_one_without_the_element()
    {
        var h = NewHarness();
        await using var context = await Launch.LaunchAsync(
            h.Engine,
            new global::E2E.LaunchOptions
            {
                Timeout = TimeSpan.FromMilliseconds(5_000),
                App = new global::E2E.LaunchApp { BundleId = ScreenHelpers.SettingsId },
            }
        );
        await context.App.OpenAsync();
        var about = context.Screen.GetByText("About");
        var missing = context.Screen.GetByText("Missing");
        Func<Task>[] matches =
        [
            () => Expect.That(about).ToHaveCountAsync(0, TimeSpan.FromMilliseconds(300)),
            () => Expect.That(about).ToBeHiddenAsync(TimeSpan.FromMilliseconds(300)),
        ];
        foreach (var match in matches)
        {
            var unread = true;
            h.Fake.Respond("snapshot", () =>
            {
                if (!unread)
                {
                    return ScreenHelpers.SettingsSnapshot;
                }

                unread = false;
                throw FakeDriver.Unreadable();
            });
            var refused = await Assert.ThrowsAsync<TestException>(match);
            Assert.Equal("ASSERTION_FAILED", refused.Code);
            Assert.False(unread);
        }

        await Expect.That(missing).ToHaveCountAsync(0);
        await Expect.That(missing).ToBeHiddenAsync();
    }

    [Fact]
    public async Task Never_passes_an_absence_on_an_Android_screen_whose_windows_do_not_answer()
    {
        var h = NewHarness(new HarnessOptions { Platform = Platform.Android });
        await using var context = await Launch.LaunchAsync(
            h.Engine,
            new global::E2E.LaunchOptions
            {
                Timeout = TimeSpan.FromMilliseconds(5_000),
                App = new global::E2E.LaunchApp { BundleId = ScreenHelpers.SettingsId },
            }
        );
        await context.App.OpenAsync();
        var reads = 0;
        h.Fake.Respond("snapshot", () =>
        {
            reads += 1;
            throw new Refusal(
                DriverErrorCode.EngineFailure,
                "snapshot: no window of the device answered, so the screen is off or its app is busy",
                retryable: true
            );
        });
        var missing = context.Screen.GetByText("Missing");
        var countError = await Assert.ThrowsAsync<TestException>(() =>
            Expect.That(missing).ToHaveCountAsync(0, TimeSpan.FromMilliseconds(300))
        );
        Assert.Contains("no window of the device answered", MessageChain(countError), StringComparison.Ordinal);
        var hiddenError = await Assert.ThrowsAsync<TestException>(() =>
            Expect.That(missing).ToBeHiddenAsync(TimeSpan.FromMilliseconds(300))
        );
        Assert.Contains("no window of the device answered", MessageChain(hiddenError), StringComparison.Ordinal);
        Assert.True(reads > 1);
    }

    [Fact]
    public async Task Fails_a_locate_whose_capture_spent_the_budget_with_the_reason_so_the_wait_ends_saying_why()
    {
        var clock = new TestClock();
        var h = NewHarness(new HarnessOptions { Platform = Platform.Android, Time = clock });
        await h.OpenHandleAsync();
        clock.ManualTimers = true;
        try
        {
            h.Fake.RespondAsync("snapshot", async () =>
            {
                await Task.Delay(TimeSpan.FromMilliseconds(600), clock, CancellationToken.None);
                throw FakeDriver.Unreadable();
            });
            var located = LocateNodes(h, TextQuery("About"), Harness.Operation(timeoutMs: 1_000));
            var settled = Assert.ThrowsAsync<EngineException>(() => located);
            await DriveUntil(settled, clock, maxMs: 1_500);
            var error = await settled;
            Assert.Equal("ENGINE_FAILURE", error.Code);
            Assert.Contains("no content to read yet", error.Message, StringComparison.Ordinal);
        }
        finally
        {
            clock.ManualTimers = false;
        }
    }

    [Fact]
    public async Task Retries_an_app_that_is_not_open_yet_only_while_launching_after_navigate_failing_after_a_snapshot_succeeds_or_after_uninstall()
    {
        Refusal NotRunning() => new(DriverErrorCode.AppNotOpen, "com.foo is not running");
        var h = NewHarness();
        await h.OpenHandleAsync();
        await h.Handle.Navigate!(new EngineNavigateOptions("myapp://orders/42"), Harness.TestCall());
        h.Fake.Respond("snapshot", () => throw NotRunning());
        var stale = await Assert.ThrowsAsync<EngineException>(() => LocateNodes(h, TextQuery("About")));
        Assert.Equal("NODE_STALE", stale.Code);
        Assert.True(stale.Retryable);
        h.Fake.Respond("snapshot", () => ScreenHelpers.SettingsSnapshot);
        Assert.Single(await LocateNodes(h, TextQuery("About")));
        h.Fake.Respond("snapshot", () => throw NotRunning());
        var invalid = await Assert.ThrowsAsync<EngineException>(() => LocateNodes(h, TextQuery("About")));
        Assert.Equal("INVALID_STATE", invalid.Code);

        var uninstalled = NewHarness();
        await uninstalled.OpenHandleAsync();
        await uninstalled.Surface.UninstallApp("com.example.app", Harness.Operation());
        uninstalled.Fake.Respond("snapshot", () => throw NotRunning());
        var afterUninstall = await Assert.ThrowsAsync<EngineException>(() =>
            LocateNodes(uninstalled, TextQuery("About"))
        );
        Assert.Equal("INVALID_STATE", afterUninstall.Code);
    }
}

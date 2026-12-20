// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.ScreenPinning;

namespace E2E.Tests.AppLogs;

/// <summary>Upstream's <c>windowed()</c>: an attempt on a fake engine that declares <c>screens</c>, <c>logs</c>, and <c>errors</c>, with what a test reads back.</summary>
internal sealed class WindowedAttempt(E2ESession session, FakeScreensEngine fake) : IAsyncDisposable
{
    public FakeScreens Windows => fake.Windows!;

    public WindowContext Context => session.Windows();

    public App App => session.App;

    public IReadOnlyList<StepRecord> Steps => session.StepRecords;

    public static async Task<WindowedAttempt> OpenAsync(bool logs = true, bool errors = true)
    {
        var fake = new FakeScreensEngine(
            new FakeEngineBehavior
            {
                Screens = true,
                Logs = logs,
                Errors = errors,
            }
        );
        return new WindowedAttempt(await ScreenPinningSession.StartAsync(fake.Handle), fake);
    }

    public void Report(AppLogEntry entry, DateTimeOffset? at = null) =>
        session.Recorder.RecordAppEvent(new AppEvent.Log(entry), at ?? AppLogsAttempt.At);

    public Task SettleAsync() => session.Recorder.AppLogs.SettleAsync();

    public ValueTask DisposeAsync() => session.DisposeAsync();
}

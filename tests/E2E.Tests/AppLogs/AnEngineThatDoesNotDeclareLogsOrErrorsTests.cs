// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.AppLogs;

/// <summary>Upstream's <c>describe('an engine that does not declare logs or errors')</c> (<c>packages/e2e/tests/unit/app-logs.test.ts</c>).</summary>
public sealed class AnEngineThatDoesNotDeclareLogsOrErrorsTests
{
    [Theory]
    [InlineData("logs")]
    [InlineData("errors")]
    public async Task Refuses_every_read_of_app_kind_with_UNSUPPORTED_CAPABILITY_and_records_the_failed_snapshot(
        string kind
    )
    {
        var attempt = AppLogsAttempt.Open(logs: kind != "logs", errors: kind != "errors");
        var message = $"app.{kind} needs an engine that declares {kind}, and the engine of this target does not";
        Task Snapshot() => kind == "logs" ? attempt.App.Logs.SnapshotAsync() : attempt.App.Errors.SnapshotAsync();
        void Watch()
        {
            _ = kind == "logs" ? attempt.App.Logs.Watch() : (object)attempt.App.Errors.Watch();
        }

        void Subscribe()
        {
            _ = kind == "logs" ? attempt.App.Logs.Subscribe(_ => { }) : attempt.App.Errors.Subscribe(_ => { });
        }

        var snapshot = await Assert.ThrowsAsync<ConfigurationException>(Snapshot);
        Assert.Equal("UNSUPPORTED_CAPABILITY", snapshot.Code);
        Assert.Equal(message, snapshot.Message);
        var watch = Assert.Throws<ConfigurationException>(Watch);
        Assert.Equal("UNSUPPORTED_CAPABILITY", watch.Code);
        Assert.Equal(message, watch.Message);
        var subscribe = Assert.Throws<ConfigurationException>(Subscribe);
        Assert.Equal("UNSUPPORTED_CAPABILITY", subscribe.Code);
        Assert.Equal(message, subscribe.Message);
        Assert.Equal(
            [($"app.{kind}.snapshot", StepStatus.Failed)],
            attempt.Steps.All().Select(step => (step.Api, step.Status))
        );
    }

    [Fact]
    public async Task Reads_the_one_it_declared()
    {
        var attempt = AppLogsAttempt.Open(errors: false);
        attempt.Report(new AppLogEntry(AppLogSource.Console, AppLogLevel.Info, "ready"));
        Assert.Equal(["ready"], AppLogsAttempt.Texts(await attempt.App.Logs.SnapshotAsync()));
    }

    [Fact]
    public async Task Refuses_it_on_a_window_screen_too()
    {
        await using var attempt = await WindowedAttempt.OpenAsync(logs: false, errors: false);
        var screen = attempt.Context.Screen;
        var logs = await Assert.ThrowsAsync<ConfigurationException>(() => screen.Logs.SnapshotAsync());
        Assert.Equal("UNSUPPORTED_CAPABILITY", logs.Code);
        Assert.Equal(
            "screen.logs needs an engine that declares logs, and the engine of this target does not",
            logs.Message
        );
        var errors = Assert.Throws<ConfigurationException>(() => screen.Errors.Watch());
        Assert.Equal("UNSUPPORTED_CAPABILITY", errors.Code);
        Assert.Equal(
            "screen.errors needs an engine that declares errors, and the engine of this target does not",
            errors.Message
        );
    }
}

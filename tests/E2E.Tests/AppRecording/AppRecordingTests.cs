// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Tests.ContextFixture;
using E2E.Tests.ScreenPinning;

namespace E2E.Tests.AppRecording;

/// <summary>The <c>it</c> outside any <c>describe</c> of upstream <c>tests/integration/app-recording.test.ts</c>.</summary>
public sealed class AppRecordingTests
{
    [Fact]
    public async Task Shares_one_recorder_across_tabs_and_follows_the_active_tab()
    {
        await using var windowed = await Windowed.StartAsync(
            new FakeEngineBehavior
            {
                OpensScreens = true,
                Video = true,
                Navigation = true,
            }
        );
        var (fake, session) = (windowed.Fake, windowed.Session);
        await session.App.OpenAsync();
        var other = await windowed.Context.NewScreenAsync();

        await other.StartRecordingAsync();
        await other.ActivateAsync();
        await session.Screen.StopRecordingAsync();

        Assert.Contains("screen.startRecording", session.StepRecords.Select(step => step.Api));
        Assert.Equal(
            [("artifacts.startVideo", null), ("artifacts.stopVideo", null)],
            fake.Operations.Where(operation => operation.Method is "artifacts.startVideo" or "artifacts.stopVideo")
                .Select(operation => (operation.Method, operation.Screen))
        );
    }
}

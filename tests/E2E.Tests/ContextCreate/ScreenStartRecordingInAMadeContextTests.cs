// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Reports;
using E2E.Tests.ScreenPinning;

namespace E2E.Tests.ContextCreate;

/// <summary>Upstream: packages/e2e/tests/integration/context-create.test.ts, describe('screen.startRecording in a made context').</summary>
public sealed class ScreenStartRecordingInAMadeContextTests
{
    private static readonly InMemoryTest Recorded = new("records a span in a made context", async session =>
    {
        await session.App.OpenAsync();
        var guest = await session.LaunchAsync(new TestLaunchOptions { Name = "guest" });
        await guest.Screen.NavigateAsync("/guest");
        await guest.Screen.StartRecordingAsync(new RecordingOptions { Name = "checkout" });
        await guest.Screen.StopRecordingAsync();
        await guest.CloseAsync();
    });

    private static async Task<(RunOutcome Outcome, FixtureProject Project)> RunAsync(FakeEngineBehavior behavior)
    {
        var engine = new FakeScreensEngine(behavior with { Navigation = true, Video = true });
        var project = RunProject.CreateProject();
        var outcome = await RunProject.RunExistingAsync(
            project,
            new RunProjectOptions
            {
                Tests = [Recorded],
                EngineDefinition = engine.Engine,
                // The test's video is off for this test, whatever the config says.
                Config = """{ "video": "off", "cleanupTimeout": 2000 }""",
            }
        );
        return (outcome, project);
    }

    private static string Tail(string path) => string.Join('/', path.Split('/')[^4..]);

    [Fact]
    public async Task Keeps_the_recording_among_the_tests_artifacts_after_the_context_closed_with_the_tests_video_off()
    {
        var (outcome, project) = await RunAsync(new FakeEngineBehavior());
        try
        {
            var attempt = RunProject.ResultByTitle(outcome, "records a span in a made context").Attempts[0];
            Assert.True(attempt.Status == AttemptStatus.Passed, attempt.Error?.Message);
            var video = Assert.Single(attempt.Artifacts, artifact => artifact.Kind == ArtifactKind.Video);
            Assert.Equal("guest", video.Actor);
            Assert.Equal("contexts/guest/recordings/001-checkout.webm", Tail(video.Path!));
            Assert.True(File.Exists(Path.Combine(project.Dir, ".e2e", "results", video.Path!)));
            var stopped = attempt.Steps.First(step => step.Api == "screen.stopRecording");
            Assert.Equal([video.Id], stopped.Artifacts);
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Keeps_a_hosted_segment_of_the_recording_as_a_link_beside_its_file_with_the_tests_video_off()
    {
        var (outcome, project) = await RunAsync(
            new FakeEngineBehavior { VideoLinks = ["https://videos.example.com/guest/1.mp4"] }
        );
        try
        {
            var attempt = RunProject.ResultByTitle(outcome, "records a span in a made context").Attempts[0];
            Assert.True(attempt.Status == AttemptStatus.Passed, attempt.Error?.Message);
            var videos = attempt.Artifacts.Where(artifact => artifact.Kind == ArtifactKind.Video).ToList();
            Assert.Equal(
                [
                    ("guest", "https://videos.example.com/guest/1.mp4"),
                    ("guest", "contexts/guest/recordings/001-checkout-part2.webm"),
                ],
                videos.Select(video => (video.Actor, video.Url ?? Tail(video.Path!)))
            );
            var link = videos[0];
            Assert.Equal("video/mp4", link.MediaType);
            Assert.Equal(ArtifactRedaction.Incomplete, link.Redaction);
            Assert.Equal(videos[1].StartedAt, link.StartedAt);
            var stopped = attempt.Steps.First(step => step.Api == "screen.stopRecording");
            Assert.Equal("guest", stopped.Actor);
            Assert.Equal(videos.Select(video => video.Id), stopped.Artifacts);
            Assert.Equal(ArtifactProducerKind.Step, link.Producer.Kind);
            Assert.Equal(stopped.Id, link.Producer.StepId);
        }
        finally
        {
            project.Cleanup();
        }
    }
}

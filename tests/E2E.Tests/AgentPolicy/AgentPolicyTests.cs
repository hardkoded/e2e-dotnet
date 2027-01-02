// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.CompilerServices;
using E2E.Experimental.VideoReview;
using E2E.Internal;
using E2E.Tests.ScreenPinning;
using E2E.Tests.VideoReview;

namespace E2E.Tests.AgentPolicy;

/// <summary>The <c>it</c>s outside any <c>describe</c> of upstream's <c>agent-policy.test.ts</c>.</summary>
public sealed class AgentPolicyTests
{
    [Fact]
    public async Task Denies_native_video_review_before_upload_for_a_session_with_an_app_secret()
    {
        var fake = new FakeScreensEngine(new FakeEngineBehavior { Video = true, Navigation = true });
        var project = RunProject.CreateProject();
        Secrecy.AppSecretScope.Value = new StrongBox<bool>();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Config = """{ "secrets": { "token": "only-in-this-fixture" } }""",
                    EngineDefinition = fake.Engine,
                    Tests = [new InMemoryTest("private recording", async session =>
                        {
                            await session.App.OpenAsync();
                            await session.Screen.StartRecordingAsync();
                            var videos = await session.Screen.StopRecordingAsync();
                            var video = Assert.IsType<RecordedVideoFile>(Assert.Single(videos));
                            Assert.EndsWith(".webm", video.Path, StringComparison.Ordinal);
                            var info = Recordings.RecordedVideoInfo(videos);
                            Assert.Equal((video.Path, true), (info?.File, info?.HasAppSecrets));
                            var side = new VideoWindow(videos, TimeSpan.Zero);
                            var offline = new OfflineProvider();
                            var error = await Assert.ThrowsAsync<AgentException>(() =>
                                Expect
                                    .That(side)
                                    .ToPassVideoReviewAsync(
                                        new VideoAssertionOptions
                                        {
                                            Reference = side,
                                            Duration = TimeSpan.FromMilliseconds(200),
                                            Native = offline.Native,
                                        }
                                    )
                            );
                            Assert.Contains("process with known app secrets", error.Message, StringComparison.Ordinal);
                            Assert.Empty(offline.Requests);
                        }) { Video = RecordingMode.Off }],
                }
            );

            var attempt = RunProject.ResultByTitle(outcome, "private recording").Attempts[0];
            Assert.True(attempt.Status == Reports.AttemptStatus.Passed, attempt.Error?.Message);
        }
        finally
        {
            Secrecy.AppSecretScope.Value = null;
            project.Cleanup();
        }
    }
}

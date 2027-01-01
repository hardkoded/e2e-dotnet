// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text;
using E2E.Experimental.VideoReview;
using E2E.Internal;
using E2E.Reports;
using E2E.Tests.ScreenPinning;
using Pairs = E2E.Experimental.VideoReview.VideoMedia;
using Reviewer = E2E.Experimental.VideoReview.VideoReview;

namespace E2E.Tests.VideoReview;

/// <summary>
/// The <c>it</c>s of upstream <c>tests/integration/video-review.test.ts</c>. Each test has an app-secret flag of its own, as upstream runs each
/// file in a process of its own. Not ported: the <c>a session</c> rows of 'waits for the upload to be deleted and reports a failed deletion',
/// since only NUnit's session runner runs a selected test, this assembly references none, and a cancel there does not abort the running test
/// (hardkoded/e2e-dotnet#5076). Partial: 'rejects altered or split recording results' cannot ask a second copy of the assembly for the
/// recording's facts, since that copy's recording types are other types.
/// </summary>
public sealed class VideoReviewIntegrationTests : IDisposable
{
    public VideoReviewIntegrationTests()
    {
        Secrecy.AppSecretScope.Value = new StrongBox<bool>();
        // The machine names no ffmpeg, whatever its environment has.
        PrepareWith(new VideoMediaHost { EnvironmentVariable = _ => null });
    }

    public void Dispose()
    {
        Secrecy.AppSecretScope.Value = null;
        Reviewer.PreparePairOverride.Value = null;
    }

    private static void PrepareWith(VideoMediaHost host) =>
        Reviewer.PreparePairOverride.Value = (reference, candidate, duration, signal) =>
            Pairs.PreparePairAsync(reference, candidate, duration, signal, host);

    private static VideoAssertionOptions Options(OfflineProvider offline, VideoWindow side, int duration = 200) =>
        new()
        {
            Reference = side,
            Duration = TimeSpan.FromMilliseconds(duration),
            Native = offline.Native,
        };

    private static VideoWindow Window(IReadOnlyList<RecordedVideo> videos, int start = 0) =>
        new(videos, TimeSpan.FromMilliseconds(start));

    /// <summary>Asserts that a review of <paramref name="side"/> is refused for <paramref name="reason"/> before anything is sent.</summary>
    private static async Task DeniedAsync(VideoWindow side, string reason, int duration = 200)
    {
        var offline = new OfflineProvider();
        var error = await Assert.ThrowsAnyAsync<E2EException>(() =>
            Expect.That(side).ToPassVideoReviewAsync(Options(offline, side, duration))
        );
        Assert.True(error.Message.Contains(reason, StringComparison.Ordinal), error.Message);
        Assert.Empty(offline.Requests);
    }

    private static async Task<IReadOnlyList<RecordedVideo>> RecordAsync(E2ESession session)
    {
        await session.App.OpenAsync();
        await session.Screen.StartRecordingAsync();
        return await session.Screen.StopRecordingAsync();
    }

    private static async Task<Reports.ReportAttempt> RunAsync(
        FakeScreensEngine fake,
        string title,
        Func<E2ESession, Task> body,
        string? baseUrl = null,
        TimeSpan? timeout = null
    )
    {
        var project = RunProject.CreateProject();
        try
        {
            var options = new RunProjectOptions
            {
                Tests = [new InMemoryTest(title, body) { Video = RecordingMode.Off, Timeout = timeout }],
                EngineDefinition = fake.Engine,
            };
            var outcome = await RunProject.RunExistingAsync(
                project,
                baseUrl is null ? options : options with { BaseUrl = baseUrl }
            );
            return RunProject.ResultByTitle(outcome, title).Attempts[0];
        }
        finally
        {
            project.Cleanup();
        }
    }

    private static void Passed(Reports.ReportAttempt attempt) =>
        Assert.True(attempt.Status == Reports.AttemptStatus.Passed, attempt.Error?.Message);

    private const string Unchanged = "unchanged array screen.stopRecording() returned";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Partial_Rejects_altered_or_split_recording_results(bool linked)
    {
        var fake = new FakeScreensEngine(
            new FakeEngineBehavior
            {
                Video = true,
                Navigation = true,
                VideoLinks = linked ? ["https://example.invalid/segment.mp4"] : [],
            }
        );

        var attempt = await RunAsync(fake, "check recording", async session =>
        {
            var videos = await RecordAsync(session);
            if (videos.Count > 1)
            {
                Assert.IsType<RecordedVideoLink>(videos[0]);
                await DeniedAsync(Window(videos), Unchanged);
                await DeniedAsync(Window([.. videos.Skip(1)]), Unchanged);
                return;
            }

            var file = Assert.IsType<RecordedVideoFile>(videos[0]);
            Assert.Equal(file.Path, Recordings.RecordedVideoInfo(videos)?.File);
            Assert.Null(Recordings.RecordedVideoInfo([.. videos]));
            await DeniedAsync(Window([.. videos]), Unchanged);
            await DeniedAsync(Window([file with { Path = file.Path + ".other.webm" }]), Unchanged);
            await File.AppendAllTextAsync(file.Path, "changed");
            await DeniedAsync(Window(videos), Unchanged);
        });

        Passed(attempt);
        Assert.Equal(linked ? 2 : 1, attempt.Artifacts.Count(artifact => artifact.Kind == ArtifactKind.Video));
    }

    [Theory]
    [InlineData("static")]
    [InlineData("unused provider")]
    [InlineData("prepared password")]
    [InlineData("prepared provider")]
    [InlineData("restored")]
    public async Task Denies_uploads_after_a_launch_with_an_app_secret_closes(string when)
    {
        var fake = new FakeScreensEngine(new FakeEngineBehavior { Video = true, Navigation = true });

        var attempt = await RunAsync(fake, "closed launch", async session =>
        {
            var clean = await RecordAsync(session);
            Secrecy.RegisterProviderKey("video", "synthetic-model-provider-key");
            Assert.False(Recordings.RecordedVideoInfo(clean)?.HasAppSecrets);

            var peer = new FakeScreensEngine();
            Task<string> Never(CancellationToken _) => throw new InvalidOperationException("the secret was read");
            var provided = new Dictionary<string, SecretProvider> { ["CODE"] = Never };
            if (when == "prepared password")
            {
                // The port's engines declare no redactions, so the password is given as the launch's secret.
                await using var owner = Launch.Prepare(
                    peer.Engine,
                    new PrepareOptions
                    {
                        Secrets = new Dictionary<string, string?> { ["app-password"] = "fixture-only-password" },
                    }
                );
            }
            else if (when == "prepared provider")
            {
                await using var owner = Launch.Prepare(peer.Engine, new PrepareOptions { SecretProviders = provided });
            }
            else if (when == "restored")
            {
                Secrecy.AdoptSecrets(
                    new AttemptScope
                    {
                        Target = null!,
                        Agents = new Dictionary<string, ResolvedAgent>(),
                        Cache = null,
                        CacheEnabled = false,
                        TestTitle = "secrecy",
                        EnginePlatform = "web",
                    },
                    [("CODE", "fixture-only-code")]
                );
            }
            else
            {
                await using var other = await Launch.LaunchAsync(
                    peer.Engine,
                    when == "static"
                        ? new LaunchOptions
                        {
                            Secrets = new Dictionary<string, string?> { ["CODE"] = "fixture-only-code" },
                        }
                        : new LaunchOptions { SecretProviders = provided }
                );
            }

            await DeniedAsync(Window(clean), "known app secrets");
            Assert.True(Recordings.RecordedVideoInfo(clean)?.HasAppSecrets);
            // Another copy of this assembly in the process knows it too.
            var copy = new AssemblyLoadContext("second-install", isCollectible: true);
            try
            {
                var secrecy = copy.LoadFromAssemblyPath(typeof(Recordings).Assembly.Location)
                    .GetType("E2E.Secrecy", throwOnError: true)!;
                var seen = secrecy.GetMethod(
                    nameof(Secrecy.ProcessHasSeenAppSecret),
                    BindingFlags.Static | BindingFlags.NonPublic
                )!;
                Assert.NotEqual(typeof(Secrecy), secrecy);
                Assert.True((bool)seen.Invoke(null, null)!);
            }
            finally
            {
                copy.Unload();
            }
        });

        Passed(attempt);
    }

    [Fact]
    public async Task Rejects_windows_past_the_stop_request_before_decoding_or_uploading()
    {
        var fake = new FakeScreensEngine(new FakeEngineBehavior { Video = true, Navigation = true });

        Passed(
            await RunAsync(fake, "check recording", async session =>
                await DeniedAsync(Window(await RecordAsync(session), 10_000), "continuous coverage")
            )
        );
    }

    [Fact]
    public async Task Denies_native_video_review_for_a_file_app_without_any_secrets()
    {
        var fake = new FakeScreensEngine(new FakeEngineBehavior { Video = true, Navigation = true });
        var page = Path.Combine(Path.GetTempPath(), "e2e-video-index.html");

        var attempt = await RunAsync(
            fake,
            "check recording",
            async session =>
            {
                var videos = await RecordAsync(session);
                var video = Assert.IsType<RecordedVideoFile>(Assert.Single(videos));
                Assert.EndsWith(".webm", video.Path, StringComparison.Ordinal);
                Assert.Null(Recordings.RecordedVideoInfo(videos));
                await DeniedAsync(Window(videos), "one WebM the web engine recorded from an HTTP");
            },
            baseUrl: new Uri(page).AbsoluteUri
        );

        Passed(attempt);
    }

    [Theory]
    [InlineData(0, 200, "set E2E_FFMPEG_PATH")]
    [InlineData(1500, 1200, "continuous coverage up to the end")]
    public async Task Checks_a_clean_recording_against_the_time_stop_was_requested(
        int stopMs,
        int duration,
        string reason
    )
    {
        var fake = new FakeScreensEngine(
            new FakeEngineBehavior
            {
                Video = true,
                Navigation = true,
                OnStopVideo = () => Task.Delay(stopMs),
            }
        );

        var attempt = await RunAsync(fake, "check recording", async session =>
        {
            await session.App.OpenAsync();
            await session.Screen.StartRecordingAsync();
            await Task.Delay(300);
            var videos = await session.Screen.StopRecordingAsync();
            await DeniedAsync(Window(videos), reason, duration);
        });

        Passed(attempt);
    }

    [Theory]
    [InlineData("app.close()", "continuous coverage up to the end")]
    [InlineData("app.open({ restart: true })", "continuous coverage up to the end")]
    [InlineData("context.storage.clear()", "continuous coverage up to the end")]
    [InlineData("context.storage.set(await context.storage.get())", "continuous coverage up to the end")]
    [InlineData("screen.close()", "continuous coverage up to the end")]
    [InlineData("app.close() and later context.storage.clear()", "continuous coverage up to the end")]
    [InlineData("(await context.newScreen()).close()", "set E2E_FFMPEG_PATH")]
    public async Task Ends_coverage_only_when_the_recorded_page_closes(string close, string reason)
    {
        var fake = new FakeScreensEngine(
            new FakeEngineBehavior
            {
                Video = true,
                Screens = true,
                OpensScreens = true,
                Navigation = true,
                Storage = true,
                CloseApp = true,
                Restarts = true,
            }
        );

        var attempt = await RunAsync(fake, "check recording", async session =>
        {
            var context = session.Windows();
            await session.App.OpenAsync();
            await session.Screen.StartRecordingAsync();
            await Task.Delay(300);
            switch (close)
            {
                case "app.close()":
                    await session.App.CloseAsync();
                    break;
                case "app.open({ restart: true })":
                    await session.App.OpenAsync(new AppOpenOptions { Restart = true });
                    break;
                case "context.storage.clear()":
                    await context.Storage.ClearAsync();
                    break;
                case "context.storage.set(await context.storage.get())":
                    await context.Storage.SetAsync(await context.Storage.GetAsync());
                    break;
                case "screen.close()":
                    await Assert.Single(await context.ScreensAsync()).CloseAsync();
                    break;
                case "app.close() and later context.storage.clear()":
                    await session.App.CloseAsync();
                    await Task.Delay(1500);
                    await context.Storage.ClearAsync();
                    break;
                default:
                    await (await context.NewScreenAsync()).CloseAsync();
                    break;
            }

            await Task.Delay(1500);
            var videos = await session.Screen.StopRecordingAsync();
            await DeniedAsync(Window(videos), "set E2E_FFMPEG_PATH");
            await DeniedAsync(Window(videos), reason, 1600);
        });

        Passed(attempt);
    }

    private const string MediaTool = """
        #!/bin/sh
        case "$0" in
          *ffprobe) printf '{"streams":[{"width":800,"height":480}],"frames":[%s]}' "$(i=0; s=""; while [ $i -lt 20 ]; do ms=$((i * 40)); printf '%s{"best_effort_timestamp_time":"%d.%03d"}' "$s" $((ms / 1000)) $((ms % 1000)); s=","; i=$((i + 1)); done)" ;;
          *) printf clip ;;
        esac
        """;

    [Theory]
    [InlineData("timeout")]
    [InlineData("not awaited")]
    public async Task Waits_for_the_upload_to_be_deleted_and_reports_a_failed_deletion(string when)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var tools = Directory.CreateTempSubdirectory("e2e-video-tools-").FullName;
        try
        {
            foreach (var tool in new[] { "ffmpeg", "ffprobe" })
            {
                var path = Path.Combine(tools, tool);
                await File.WriteAllTextAsync(path, MediaTool.ReplaceLineEndings("\n") + "\n", new UTF8Encoding(false));
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }

            PrepareWith(
                new VideoMediaHost
                {
                    EnvironmentVariable = name => name == "E2E_FFMPEG_PATH" ? Path.Combine(tools, "ffmpeg") : null,
                }
            );
            var reviewing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var deleted = false;
            var offline = new OfflineProvider(
                new()
                {
                    Deleted = false,
                    OnDelete = async () =>
                    {
                        await Task.Delay(300);
                        deleted = true;
                    },
                    OnReview = signal =>
                    {
                        reviewing.TrySetResult();
                        return Task.Delay(Timeout.Infinite, signal);
                    },
                }
            );
            async Task Body(E2ESession session)
            {
                await session.App.OpenAsync();
                await session.Screen.StartRecordingAsync();
                await Task.Delay(300);
                var side = Window(await session.Screen.StopRecordingAsync());
                var pending = Expect.That(side).ToPassVideoReviewAsync(Options(offline, side));
                if (when == "not awaited")
                {
                    await reviewing.Task;
                }
                else
                {
                    await pending;
                }
            }

            var fake = new FakeScreensEngine(new FakeEngineBehavior { Video = true, Navigation = true });
            var attempt = await RunAsync(
                fake,
                "review",
                Body,
                timeout: TimeSpan.FromSeconds(when == "timeout" ? 5 : 20)
            );

            Assert.Equal(when == "timeout" ? "TEST_TIMEOUT" : "STEP_NOT_AWAITED", attempt.Error?.Code);
            Assert.True(deleted);
            Assert.Contains(
                "deletion was not confirmed. Submitted filename comparison-",
                Assert.Single(attempt.SecondaryErrors).Message,
                StringComparison.Ordinal
            );
        }
        finally
        {
            Directory.Delete(tools, recursive: true);
        }
    }
}

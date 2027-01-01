// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using E2E.Experimental.VideoReview;
using E2E.Internal;
using Vercel.AI;
using Vercel.AI.OpenAI;
using Reviewer = E2E.Experimental.VideoReview.VideoReview;

namespace E2E.Tests.VideoReview;

/// <summary>
/// The <c>it</c>s of upstream <c>tests/unit/video-review.test.ts</c>. The pair is prepared by a stand-in, as upstream mocks
/// <c>video-media.ts</c>. Not ported, because the C# types rule each case out: 'reads recordings whose fields are getters' and 'reviews
/// what each call was given when overlapping calls share the same objects' (the options are immutable), 'refuses before preparing media
/// when the optional video adapter is missing', 'refuses before preparing media when the optional AI SDK cannot upload' and 'requires
/// both SDK capabilities before upload' (the package references its SDK), and 'does not contact a provider that cannot delete, selects
/// another model or is not OpenAI' (<c>NativeReview.Provider</c> is an <c>OpenAIProvider</c>).
/// </summary>
public sealed class VideoReviewTests : IDisposable
{
    private static readonly VideoWindow Side = new([], TimeSpan.Zero);
    private static readonly TimeSpan Duration = TimeSpan.FromMilliseconds(200);
    private const string Unread = "Video review: the model did not read every frame, so its verdict was not used.";

    private readonly List<(
        VideoWindow Reference,
        VideoWindow Candidate,
        TimeSpan Duration,
        CancellationToken Signal
    )> _prepared = [];
    private PreparedVideo _pair = new(Encoding.UTF8.GetBytes("silent video"), 1600, 480);
    private Action? _preparing;

    public VideoReviewTests() =>
        Reviewer.PreparePairOverride.Value = (reference, candidate, duration, signal) =>
        {
            lock (_prepared)
            {
                _prepared.Add((reference, candidate, duration, signal));
            }

            _preparing?.Invoke();
            return Task.FromResult(_pair);
        };

    public void Dispose()
    {
        Reviewer.PreparePairOverride.Value = null;
        Reviewer.TimeoutDivisor.Value = null;
    }

    private static VideoAssertionOptions Options(NativeReview native) =>
        new()
        {
            Reference = Side,
            Duration = Duration,
            Native = native,
        };

    private static Task<VideoVerdict> Review(NativeReview native) => Reviewer.ReviewVideoAsync(Side, Options(native));

    private static VideoVerdict Reviewed => new("defect", "The right panel vanishes.", 40, 120);

    private static JsonObject VerdictOf(string outcome) =>
        outcome == "defect"
            ? OfflineProvider.Defect()
            : OfflineProvider.Answer(outcome, null, null, "The right panel vanishes.");

    private static ValueExpectation<VideoWindow> Check(VideoWindow window, string? message = null) =>
        Expect.That(window, message);

    [Theory]
    [InlineData("ok", false)]
    [InlineData("defect", true)]
    public async Task Passes_on_a_verified_verdict_once(string outcome, bool negated)
    {
        var offline = new OfflineProvider(new() { Answer = VerdictOf(outcome) });
        var candidate = new VideoWindow([], TimeSpan.FromMilliseconds(80));
        var check = Check(candidate, "Checkout");

        await (negated ? check.Not : check).ToPassVideoReviewAsync(Options(offline.Native));

        var prepared = Assert.Single(_prepared);
        Assert.Equal((Side, candidate, Duration), (prepared.Reference, prepared.Candidate, prepared.Duration));
        Assert.Equal(OfflineProvider.Sequence, offline.Requests);
    }

    [Theory]
    [InlineData("defect", false, "found a defect from 40 to 120 ms after start: The right panel vanishes.")]
    [InlineData("ok", true, "found no defect: The right panel vanishes.")]
    [InlineData("uncertain", false, "failed because the video review was uncertain: The right panel vanishes.")]
    [InlineData("uncertain", true, "failed because the video review was uncertain: The right panel vanishes.")]
    public async Task Fails_on_a_verified_verdict_once(string outcome, bool negated, string failure)
    {
        var offline = new OfflineProvider(new() { Answer = VerdictOf(outcome) });
        var candidate = new VideoWindow([], TimeSpan.FromMilliseconds(80));
        var check = Check(candidate, "Checkout");

        var error = await Assert.ThrowsAnyAsync<E2EException>(() =>
            (negated ? check.Not : check).ToPassVideoReviewAsync(Options(offline.Native))
        );

        Assert.Equal(outcome == "uncertain" ? "ASSERTION_INCONCLUSIVE" : "ASSERTION_FAILED", error.Code);
        Assert.Equal($"Checkout: expect(...).{(negated ? "not." : "")}toPassVideoReview() {failure}", error.Message);
        var prepared = Assert.Single(_prepared);
        Assert.Equal((Side, candidate, Duration), (prepared.Reference, prepared.Candidate, prepared.Duration));
        Assert.Equal(OfflineProvider.Sequence, offline.Requests);
    }

    [Fact]
    public async Task Treats_a_defect_at_one_instant_as_a_defect()
    {
        OfflineOptions answer = new()
        {
            Answer = OfflineProvider.Answer("defect", 80, 80, "The right panel vanishes."),
        };

        var error = await Assert.ThrowsAsync<TestException>(() =>
            Check(Side).ToPassVideoReviewAsync(Options(new OfflineProvider(answer).Native))
        );
        Assert.Equal("ASSERTION_FAILED", error.Code);
        Assert.Equal(
            "expect(...).toPassVideoReview() found a defect at 80 ms after start: The right panel vanishes.",
            error.Message
        );
        await Check(Side).Not.ToPassVideoReviewAsync(Options(new OfflineProvider(answer).Native));
        var undeleted = await Assert.ThrowsAsync<AgentException>(() =>
            Review(new OfflineProvider(answer with { Deleted = false }).Native)
        );
        Assert.Contains(
            "The review answered defect at 80 ms: The right panel vanishes.",
            undeleted.Message,
            StringComparison.Ordinal
        );
    }

    [Theory]
    [InlineData("toPass")]
    [InlineData("negated")]
    [InlineData("poll")]
    [InlineData("nested")]
    public async Task Refuses_native_video_inside_a_retry_before_preparing_or_uploading_either_clip(string mode)
    {
        var offline = new OfflineProvider();
        var pass = new PassOptions
        {
            Timeout = TimeSpan.FromMilliseconds(500),
            Intervals = [TimeSpan.FromMilliseconds(10)],
        };
        var calls = 0;
        async Task<bool> Block()
        {
            calls++;
            await Check(Side).ToPassVideoReviewAsync(Options(offline.Native));
            return true;
        }

        Task Poll() =>
            Expect.Poll(Block, new PollOptions { Timeout = pass.Timeout, Intervals = pass.Intervals }).ToBeAsync(true);
        Task Run() =>
            mode switch
            {
                "poll" => Poll(),
                "nested" => Expect.That((Func<Task>)Poll).ToPassAsync(pass),
                "negated" => Expect.That((Func<Task>)Block).Not.ToPassAsync(pass),
                _ => Expect.That((Func<Task>)Block).ToPassAsync(pass),
            };

        var error = await Assert.ThrowsAsync<TestException>(Run);

        Assert.Equal("INVALID_ARGUMENT", error.Code);
        Assert.Contains(
            "expect(...).toPassVideoReview() cannot run inside toPass or expect.poll",
            error.Message,
            StringComparison.Ordinal
        );
        Assert.Equal(1, calls);
        Assert.Empty(_prepared);
        Assert.Empty(offline.Requests);
    }

    [Fact]
    public async Task Rejects_a_negated_retry_before_validating_review_options()
    {
        var offline = new OfflineProvider();
        VideoAssertionOptions[] invalid =
        [
            null!,
            new()
            {
                Reference = null!,
                Duration = Duration,
                Native = offline.Native,
            },
        ];

        foreach (var options in invalid)
        {
            Func<Task> check = () => Check(Side).ToPassVideoReviewAsync(options);
            var error = await Assert.ThrowsAsync<TestException>(() =>
                Expect.That(check).Not.ToPassAsync(new PassOptions { Timeout = TimeSpan.FromMilliseconds(500) })
            );
            Assert.Equal("INVALID_ARGUMENT", error.Code);
            Assert.Contains("toPass or expect.poll", error.Message, StringComparison.Ordinal);
        }

        Assert.Empty(_prepared);
        Assert.Empty(offline.Requests);
    }

    [Fact]
    public async Task Never_interprets_missing_evidence_or_a_cleanup_failure_as_a_successful_negation()
    {
        foreach (
            var (options, reason) in new (OfflineOptions, string)[]
            {
                (new() { Output = [] }, "did not read every frame"),
                (new() { Deleted = false }, "deletion was not confirmed"),
            }
        )
        {
            var offline = new OfflineProvider(options);
            var error = await Assert.ThrowsAnyAsync<E2EException>(() =>
                Check(Side).Not.ToPassVideoReviewAsync(Options(offline.Native))
            );
            Assert.Contains(reason, error.Message, StringComparison.Ordinal);
            Assert.Equal(OfflineProvider.Sequence, offline.Requests);
        }
    }

    [Fact]
    public async Task Tracks_abandoned_work_and_cannot_upload_after_the_phase_ends_during_encoding()
    {
        var offline = new OfflineProvider();
        var scope = new PollScope("the test body");
        TestException? abandoned = null;
        _preparing = () => abandoned = scope.Close();

        var work = PollScopes.RunInPollScope(scope, () => Check(Side).ToPassVideoReviewAsync(Options(offline.Native)));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => work);
        Assert.Equal("STEP_NOT_AWAITED", abandoned!.Code);
        Assert.Contains("expect(...).toPassVideoReview()", abandoned.Message, StringComparison.Ordinal);
        Assert.True(Assert.Single(_prepared).Signal.IsCancellationRequested);
        Assert.Empty(offline.Requests);
    }

    [Fact]
    public async Task Deletes_a_clip_when_the_phase_ends_during_upload_without_starting_a_model_request()
    {
        var scope = new PollScope("the test body");
        var offline = new OfflineProvider(new() { OnUpload = () => scope.Close() });

        var work = PollScopes.RunInPollScope(scope, () => Check(Side).ToPassVideoReviewAsync(Options(offline.Native)));

        var error = await Assert.ThrowsAsync<AgentException>(() => work);
        Assert.Equal("CANCELLED", error.Code);
        Assert.Equal(["POST /v1/files", "DELETE /v1/files/" + OfflineProvider.FileId], offline.Requests);
    }

    private static async Task<T> InAttemptAsync<T>(Func<Action, List<Exception>, Task<T>> run)
    {
        using var test = new CancellationTokenSource();
        List<Exception> secondary = [];
        Attempts.Reserve();
        using var budget = new AttemptBudget(CancellationTokenSource.CreateLinkedTokenSource(test.Token));
        using var published = Attempts.PublishAttempt(
            new PublishedAttempt
            {
                AttemptId = "video",
                Budget = budget,
                RecordSecondaryError = error =>
                {
                    lock (secondary)
                    {
                        secondary.Add(error);
                    }
                },
            }
        );
        return await run(test.Cancel, secondary);
    }

    [Fact]
    public async Task Honors_the_attempt_cancellation_even_before_the_assertion_scope_closes()
    {
        var offline = new OfflineProvider();

        await InAttemptAsync(
            async (cancel, _) =>
            {
                cancel();
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                    Check(Side).ToPassVideoReviewAsync(Options(offline.Native))
                );
                return 0;
            }
        );

        Assert.Empty(_prepared);
        Assert.Empty(offline.Requests);
    }

    [Fact]
    public async Task Reports_an_interrupted_review_that_is_still_awaited_once()
    {
        var errors = await InAttemptAsync(
            async (cancel, secondary) =>
            {
                var offline = new OfflineProvider(
                    new()
                    {
                        Deleted = false,
                        OnReview = _ =>
                        {
                            cancel();
                            return Task.CompletedTask;
                        },
                    }
                );
                var error = await Assert.ThrowsAsync<AgentException>(() =>
                    Check(Side).ToPassVideoReviewAsync(Options(offline.Native))
                );
                Assert.Contains("deletion was not confirmed", error.Message, StringComparison.Ordinal);
                return secondary;
            }
        );

        Assert.Empty(errors);
    }

    [Fact]
    public async Task Never_reports_a_call_from_a_finished_phase_on_the_attempt_that_is_running_now()
    {
        var offline = new OfflineProvider();
        var finished = new PollScope("the test body");
        finished.Close();

        var errors = await InAttemptAsync(
            async (_, secondary) =>
            {
                var late = PollScopes.RunInPollScope(finished, () =>
                    Check(Side).ToPassVideoReviewAsync(Options(offline.Native with { Model = "gpt-6.2-sol" }))
                );
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => late);
                return secondary;
            }
        );

        Assert.Empty(errors);
        Assert.Empty(offline.Requests);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Keeps_an_abandoned_phase_open_until_the_upload_is_deleted_and_records_a_failed_deletion(
        bool deleted
    )
    {
        var scope = new PollScope("the test body");
        var reviewing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var offline = new OfflineProvider(
            new()
            {
                Deleted = deleted,
                OnReview = async signal =>
                {
                    var aborted = Task.Delay(Timeout.Infinite, signal);
                    scope.Close();
                    reviewing.SetResult();
                    await aborted;
                },
            }
        );

        var errors = await InAttemptAsync(
            async (_, secondary) =>
            {
                var abandoned = PollScopes.RunInPollScope(scope, () =>
                    Check(Side).ToPassVideoReviewAsync(Options(offline.Native))
                );
                var observed = abandoned.ContinueWith(task => task.Exception, TaskScheduler.Default);
                await reviewing.Task.WaitAsync(TimeSpan.FromSeconds(10));
                await scope.SettleAsync();
                return secondary.Select(error => error.Message).ToList();
            }
        );

        Assert.Equal(OfflineProvider.Sequence, offline.Requests);
        Assert.Matches(
            deleted
                ? @"\A\z"
                : @"\AVideo review was cancelled\. Video upload deletion was not confirmed\. Submitted filename comparison-",
            string.Join(",", errors)
        );
    }

    [Fact]
    public async Task Rejects_invalid_matcher_options_before_any_media_or_model_work()
    {
        var offline = new OfflineProvider();
        var valid = Options(offline.Native);
        foreach (
            var (options, diagnostic) in new (VideoAssertionOptions?, string)[]
            {
                (null, "requires native video review"),
                (valid with { Native = null! }, "requires native video review"),
                (valid with { Reference = null! }, "candidate and reference recordings"),
            }
        )
        {
            var error = await Assert.ThrowsAsync<TestException>(() => Check(Side).ToPassVideoReviewAsync(options!));
            Assert.Equal("INVALID_ARGUMENT", error.Code);
            Assert.Contains(diagnostic, error.Message, StringComparison.Ordinal);
        }

        var noWindow = await Assert.ThrowsAsync<TestException>(() => Check(null!).ToPassVideoReviewAsync(valid));
        Assert.Equal("INVALID_ARGUMENT", noWindow.Code);
        Assert.Empty(_prepared);
        Assert.Empty(offline.Requests);
    }

    [Fact]
    public async Task Masks_a_known_provider_key_in_the_prompt_before_sending_it()
    {
        const string Key = "synthetic-provider-key-for-the-prompt";
        Secrecy.RegisterProviderKey("video", Key);
        var offline = new OfflineProvider();

        await Review(offline.Native with { Prompt = $"Watch the panel {Key}" });

        var prompt = Assert.Single(offline.Prompts);
        Assert.Contains("Watch the panel <secret:video>", prompt, StringComparison.Ordinal);
        Assert.DoesNotContain(Key, prompt, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Keeps_the_review_out_of_AI_traces_which_would_store_every_unmasked_frame()
    {
        var before = TelemetryRegistry.Integrations;
        var seen = DispatchProxy.Create<ITelemetry, SeenTelemetry>();
        TelemetryRegistry.Integrations = [seen];
        try
        {
            await Review(new OfflineProvider().Native);
            Assert.Equal(0, ((SeenTelemetry)seen).Calls);
        }
        finally
        {
            TelemetryRegistry.Integrations = before;
        }
    }

    [Fact]
    public async Task Adds_a_failed_deletion_to_a_hook_error_whose_message_is_read_only()
    {
        var target = new BuiltInTarget("web", "web", new Dictionary<string, string>(), null);
        var attempt = new SuiteAttempt(
            new SuiteAttemptContext(
                new InMemorySuiteAttemptHost(target, new WorkerFixturePool(target)),
                TimeSpan.FromSeconds(5),
                TimeSpan.FromSeconds(1),
                new PassOptions(),
                ExpectRetry.DefaultIntervals
            )
        );

        var error = await Assert.ThrowsAnyAsync<Exception>(() =>
            attempt.WithinAsync(
                "hook",
                TimeSpan.FromSeconds(1),
                usesEngine: false,
                "a hook",
                settable: false,
                (_, _, _) =>
                {
                    TestTimeout
                        .CurrentSuiteHook()!
                        .RecordSecondaryError!(
                            new AgentException("MODEL_PROVIDER_FAILED", "deletion was not confirmed")
                        );
                    throw new InvalidOperationException("aborted");
                },
                CancellationToken.None
            )
        );

        Assert.Matches(@"aborted\ndeletion was not confirmed\z", error.Message);
    }

    /// <summary>.NET-only: a .NET message cannot be appended to, so the hook error is rebuilt.</summary>
    [Fact]
    public async Task Keeps_the_kind_and_the_retry_claim_of_a_hook_error_it_adds_to()
    {
        var target = new BuiltInTarget("web", "web", new Dictionary<string, string>(), null);
        var attempt = new SuiteAttempt(
            new SuiteAttemptContext(
                new InMemorySuiteAttemptHost(target, new WorkerFixturePool(target)),
                TimeSpan.FromSeconds(5),
                TimeSpan.FromSeconds(1),
                new PassOptions(),
                ExpectRetry.DefaultIntervals
            )
        );
        var busy = HostReservations.ResourceBusy("engine web is busy");

        var error = await Assert.ThrowsAnyAsync<Exception>(() =>
            attempt.WithinAsync(
                "hook",
                TimeSpan.FromSeconds(1),
                usesEngine: false,
                "a hook",
                settable: false,
                (_, _, _) =>
                {
                    TestTimeout
                        .CurrentSuiteHook()!
                        .RecordSecondaryError!(
                            new AgentException("MODEL_PROVIDER_FAILED", "deletion was not confirmed")
                        );
                    throw busy;
                },
                CancellationToken.None
            )
        );

        var told = ErrorSerializer.Classify(error);
        Assert.Equal(("infrastructure", "ENGINE_FAILURE", true), (told.Category, told.Code, told.Retryable));
        Assert.Equal("engine web is busy\ndeletion was not confirmed", told.Message);
    }

    public class SeenTelemetry : DispatchProxy
    {
        private int _calls;

        public int Calls => _calls;

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            var type = targetMethod!.ReturnType;
            return type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Func<,,>)
                ? typeof(SeenTelemetry)
                    .GetMethod(nameof(Counting), BindingFlags.Instance | BindingFlags.NonPublic)!
                    .MakeGenericMethod(type.GetGenericArguments()[0])
                    .Invoke(this, null)
                : null;
        }

        private Func<T, CancellationToken, Task> Counting<T>() =>
            (_, _) =>
            {
                Interlocked.Increment(ref _calls);
                return Task.CompletedTask;
            };
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Waits_for_held_cleanup_before_a_hook_ends(bool fails)
    {
        var cleaned = 0;
        var failure = new InvalidOperationException("hook failed");

        var error = await Record.ExceptionAsync(() =>
            RealmManager.RunHookAsync(
                "hook",
                () =>
                {
                    PollScopes
                        .CurrentPollScope()!
                        .HoldForCleanup(Task.Delay(50).ContinueWith(_ => cleaned++, TaskScheduler.Default));
                    return fails ? throw failure : Task.CompletedTask;
                },
                TimeSpan.FromSeconds(1)
            )
        );

        Assert.Same(fails ? failure : null, error);
        Assert.Equal(1, cleaned);
    }

    [Fact]
    public async Task Requires_explicit_consent_before_preparing_or_uploading_a_clip()
    {
        var offline = new OfflineProvider();

        var error = await Assert.ThrowsAsync<TestException>(() =>
            Check(Side).ToPassVideoReviewAsync(Options(offline.Native with { AllowUnredactedUpload = false }))
        );

        Assert.Contains("allowUnredactedUpload", error.Message, StringComparison.Ordinal);
        Assert.Empty(_prepared);
        Assert.Empty(offline.Requests);
    }

    [Theory]
    [InlineData("gpt-6.2-sol")]
    [InlineData("unrecognized-model")]
    public async Task Refuses_a_model_before_preparing_media(string unsupported)
    {
        var offline = new OfflineProvider();

        var error = await Assert.ThrowsAsync<AgentException>(() =>
            Check(Side).ToPassVideoReviewAsync(Options(offline.Native with { Model = unsupported }))
        );

        Assert.Equal("MODEL_UNAVAILABLE", error.Code);
        Assert.Contains("No native video support", error.Message, StringComparison.Ordinal);
        Assert.Empty(_prepared);
        Assert.Empty(offline.Requests);
    }

    private async Task RejectsAndDeletesAsync(IReadOnlyList<JsonObject> output, string reason)
    {
        var offline = new OfflineProvider(new() { Output = output });
        var error = await Assert.ThrowsAsync<AgentException>(() => Review(offline.Native));
        Assert.EndsWith(reason, error.Message, StringComparison.Ordinal);
        Assert.Equal(OfflineProvider.Sequence, offline.Requests);
    }

    private static JsonObject With(JsonObject item, string name, JsonNode? value)
    {
        item[name] = value;
        return item;
    }

    private static IEnumerable<JsonObject> Moved(double by) =>
        OfflineProvider
            .Frames()
            .Select(frame => With(frame, "timestamp_seconds", frame["timestamp_seconds"]!.GetValue<double>() + by));

    [Theory]
    [InlineData("no reads")]
    [InlineData("lower frame rate")]
    [InlineData("audio only")]
    [InlineData("a different upload")]
    [InlineData("only one side")]
    [InlineData("thumbnail frames")]
    [InlineData("an unsupported compression setting")]
    [InlineData("duplicate timestamps")]
    [InlineData("a frame past the window")]
    [InlineData("off-grid times")]
    [InlineData("a missing frame")]
    [InlineData("timestamps without images")]
    public Task Rejects_an_incomplete_read_and_deletes_the_upload(string kind)
    {
        JsonObject Read(string name, JsonNode? value) => With(OfflineProvider.Read(), name, value);
        IReadOnlyList<JsonObject> output = kind switch
        {
            "no reads" => [],
            "lower frame rate" => [Read("frames", new JsonObject { ["fps"] = 10 }), OfflineProvider.Images()],
            "audio only" => [Read("modalities", new JsonArray("audio")), OfflineProvider.Images()],
            "a different upload" => [Read("file_id", "file-other"), OfflineProvider.Images()],
            "only one side" =>
            [
                Read(
                    "frames",
                    new JsonObject
                    {
                        ["fps"] = 25,
                        ["crop"] = new JsonObject
                        {
                            ["x"] = 0,
                            ["y"] = 0,
                            ["width"] = 100,
                            ["height"] = 120,
                        },
                    }
                ),
                OfflineProvider.Images(),
            ],
            "thumbnail frames" => [Read("frames", Sized(64, 18)), OfflineProvider.Images()],
            "an unsupported compression setting" => [Read("compression", 0.5), OfflineProvider.Images()],
            "duplicate timestamps" =>
            [
                OfflineProvider.Read(),
                OfflineProvider.Images(OfflineProvider.Frames().Select(frame => With(frame, "timestamp_seconds", 0))),
            ],
            "a frame past the window" => [OfflineProvider.Read(), OfflineProvider.Images(Moved(0.04))],
            "off-grid times" => [OfflineProvider.Read(), OfflineProvider.Images(Moved(0.01))],
            "a missing frame" => [OfflineProvider.Read(), OfflineProvider.Images(OfflineProvider.Frames().Skip(1))],
            _ =>
            [
                OfflineProvider.Read(),
                OfflineProvider.Images(
                    OfflineProvider
                        .Frames()
                        .Select(frame => new JsonObject
                        {
                            ["timestamp_seconds"] = frame["timestamp_seconds"]!.GetValue<double>(),
                        })
                ),
            ],
        };
        return RejectsAndDeletesAsync(output, Unread);
    }

    [Theory]
    [InlineData("two results")]
    [InlineData("two reads of the same upload")]
    [InlineData("a blank call ID")]
    public Task Reports_ambiguous_read_evidence_and_deletes_the_upload(string kind)
    {
        IReadOnlyList<JsonObject> output = kind switch
        {
            "two results" =>
            [
                OfflineProvider.Read(),
                OfflineProvider.Images(),
                OfflineProvider.Images(id: "duplicate"),
            ],
            "two reads of the same upload" =>
            [
                OfflineProvider.Read(),
                OfflineProvider.Read(id: "second"),
                OfflineProvider.Images(),
            ],
            _ => [OfflineProvider.Read(callId: " "), OfflineProvider.Images(callId: " ")],
        };
        return RejectsAndDeletesAsync(output, "do not match their results.");
    }

    [Fact]
    public async Task Hides_the_SDK_error_for_an_unrelated_tool_result_and_deletes_the_upload()
    {
        var offline = new OfflineProvider(
            new() { Output = [OfflineProvider.Read(), OfflineProvider.Images(callId: "other")] }
        );

        var error = await Assert.ThrowsAsync<AgentException>(() => Review(offline.Native));

        Assert.Equal("Video review failed.", error.Message);
        Assert.Equal(OfflineProvider.Sequence, offline.Requests);
    }

    private static JsonObject Evidence(string evidence) => OfflineProvider.Answer("defect", 40, 120, evidence);

    [Fact]
    public async Task Shows_the_evidence_as_one_short_line_without_control_characters_known_keys_or_the_file_ID()
    {
        const string Key = "synthetic-provider-key-in-evidence";
        Secrecy.RegisterProviderKey("video", Key);
        var offline = new OfflineProvider(
            new()
            {
                Answer = Evidence(
                    $"Shows {Key} in {OfflineProvider.FileId}\n\u0007\u001b[31mred {new string('x', 400)}"
                ),
            }
        );

        var verdict = await Review(offline.Native);

        Assert.Matches(@"\AShows <secret:video> in \[file\] \uFFFDred x+\.\.\.\z", verdict.Evidence);
        Assert.Equal(303, verdict.Evidence.Length);
    }

    [Fact]
    public async Task Hides_a_file_ID_or_key_that_control_sequences_split()
    {
        const string Key = "synthetic-provider-key-split-by-escapes";
        Secrecy.RegisterProviderKey("video", Key);
        static string Split(string text) => text[..8] + "\u001b[31m" + text[8..];
        var offline = new OfflineProvider(
            new() { Answer = Evidence($"Shows {Split(Key)} in {Split(OfflineProvider.FileId)}.") }
        );

        var verdict = await Review(offline.Native);

        Assert.Equal("Shows <secret:video> in [file].", verdict.Evidence);
    }

    private static JsonObject Sized(int width, int height) =>
        new()
        {
            ["fps"] = 25,
            ["size"] = new JsonObject { ["width"] = width, ["height"] = height },
        };

    private OfflineProvider SizedRead(int w, int h, int width, int height)
    {
        _pair = new PreparedVideo(Encoding.UTF8.GetBytes("silent video"), w, h);
        var read = With(With(OfflineProvider.Read(), "frames", Sized(width, height)), "compression", 0.05);
        return new OfflineProvider(new() { Output = [read, OfflineProvider.Images()] });
    }

    [Theory]
    [InlineData(1600, 480, 1600, 480)]
    [InlineData(1600, 480, 960, 288)]
    [InlineData(1280, 442, 960, 331)]
    [InlineData(1280, 442, 960, 332)]
    public async Task Accepts_the_composite_read_at_a_size(int w, int h, int width, int height)
    {
        var offline = SizedRead(w, h, width, height);
        Assert.Equal(Reviewed, await Review(offline.Native));
        Assert.Equal(OfflineProvider.Sequence, offline.Requests);
    }

    [Theory]
    [InlineData(1600, 480, 960, 287)]
    [InlineData(1600, 480, 800, 288)]
    [InlineData(1600, 480, 3200, 960)]
    [InlineData(800, 240, 960, 288)]
    public async Task Rejects_the_composite_read_at_a_size(int w, int h, int width, int height)
    {
        var offline = SizedRead(w, h, width, height);
        var error = await Assert.ThrowsAsync<AgentException>(() => Review(offline.Native));
        Assert.Equal(Unread, error.Message);
        Assert.Equal(OfflineProvider.Sequence, offline.Requests);
    }

    [Fact]
    public async Task Counts_the_original_frames_when_a_separate_thumbnail_read_is_also_present()
    {
        var full = OfflineProvider.Read(id: "full", callId: "full");
        full["frames"] = new JsonObject
        {
            ["fps"] = 25,
            ["size"] = null,
            ["crop"] = null,
        };
        full["compression"] = null;
        var offline = new OfflineProvider(
            new()
            {
                Output =
                [
                    With(OfflineProvider.Read(), "frames", Sized(64, 18)),
                    OfflineProvider.Images(),
                    full,
                    OfflineProvider.Images(id: "original", callId: "full"),
                ],
            }
        );

        Assert.Equal(Reviewed, await Review(offline.Native));
        Assert.Equal(OfflineProvider.Sequence, offline.Requests);
    }

    [Fact]
    public async Task Uses_a_full_read_that_follows_a_failed_one()
    {
        var offline = new OfflineProvider(
            new()
            {
                Output =
                [
                    OfflineProvider.Read(),
                    With(OfflineProvider.Images(), "output", "The read failed."),
                    OfflineProvider.Read(id: "again", callId: "again"),
                    OfflineProvider.Images(id: "read", callId: "again"),
                ],
            }
        );

        Assert.Equal(Reviewed, await Review(offline.Native));
        Assert.Equal(OfflineProvider.Sequence, offline.Requests);
    }

    [Fact]
    public async Task Combines_adjacent_server_reads_and_counts_overlapping_frames_once()
    {
        var offline = new OfflineProvider(
            new()
            {
                Output =
                [
                    With(OfflineProvider.Read(), "end_seconds", 0.12),
                    OfflineProvider.Images(OfflineProvider.Frames().Take(3)),
                    With(OfflineProvider.Read(id: "second", callId: "second"), "start_seconds", 0.08),
                    OfflineProvider.Images(OfflineProvider.Frames().Skip(2), id: "rest", callId: "second"),
                ],
                Answer = OfflineProvider.Answer("defect", 0, 200, "The right panel vanishes."),
            }
        );

        var verdict = await Review(offline.Native);

        Assert.Equal(("defect", 0L, 200L), (verdict.Outcome, verdict.FromMs, verdict.ToMs));
    }

    [Theory]
    [InlineData("""{"toMs":201}""")]
    [InlineData("""{"fromMs":-1}""")]
    [InlineData("""{"fromMs":160}""")]
    [InlineData("""{"fromMs":200,"toMs":200}""")]
    [InlineData("""{"fromMs":null}""")]
    [InlineData("""{"toMs":null}""")]
    [InlineData("""{"evidence":"  "}""")]
    [InlineData("""{"outcome":"ok","fromMs":null}""")]
    [InlineData("""{"outcome":"uncertain","toMs":null}""")]
    public async Task Rejects_invalid_review_fields_and_deletes_the_upload(string fields)
    {
        var answer = OfflineProvider.Defect();
        foreach (var (name, value) in JsonNode.Parse(fields)!.AsObject())
        {
            answer[name] = value?.DeepClone();
        }

        var offline = new OfflineProvider(new() { Answer = answer });

        var error = await Assert.ThrowsAsync<AgentException>(() => Review(offline.Native));

        Assert.Contains(
            fields.Contains("evidence", StringComparison.Ordinal)
                ? "gave no reason for its verdict"
                : "gave an invalid defect time range",
            error.Message,
            StringComparison.Ordinal
        );
        Assert.Equal(OfflineProvider.Sequence, offline.Requests);
    }

    private const string RejectedKey =
        "; the provider rejected the credential the model instance was created with: check the variable the provider package reads, or the key passed at construction.";

    [Theory]
    [InlineData("/v1/responses", 401, "Video review failed (HTTP 401)" + RejectedKey, 3)]
    [InlineData("/v1/responses", 503, "Video review failed (HTTP 503).", 3)]
    [InlineData("/v1/files", 401, "Video upload failed (HTTP 401)" + RejectedKey, 1)]
    public async Task Names_a_failed_request_with_its_HTTP_status_once_without_the_provider_text(
        string fail,
        int status,
        string message,
        int sent
    )
    {
        var offline = new OfflineProvider(new() { Fail = fail, Status = status });

        var error = await Assert.ThrowsAsync<AgentException>(() => Review(offline.Native));

        Assert.Equal(("MODEL_PROVIDER_FAILED", message), (error.Code, error.Message));
        Assert.Equal(OfflineProvider.Sequence.Take(sent), offline.Requests);
    }

    [Theory]
    [InlineData("POST /v1/files", @"\AVideo upload failed \(timed out\)\. Submitted filename comparison-")]
    [InlineData("POST /v1/responses", @"\AVideo review failed \(timed out\)\.\z")]
    [InlineData("DELETE /v1/files/", @"\AVideo upload deletion was not confirmed\.")]
    public async Task Gives_up_on_a_provider_that_never_answers_even_if_it_ignores_the_abort_signal(
        string stuck,
        string message
    )
    {
        var offline = new OfflineProvider(new() { Stuck = stuck });
        Reviewer.TimeoutDivisor.Value = 30;

        var error = await Assert.ThrowsAsync<AgentException>(() =>
            Review(offline.Native).WaitAsync(TimeSpan.FromSeconds(30))
        );

        Assert.Matches(message, error.Message);
    }

    [Theory]
    [InlineData("prose", "I see no defect.", null, "MODEL_OUTPUT_INVALID")]
    [InlineData("a cut-off verdict", "{\"outcome\":\"def", "max_output_tokens", "MODEL_OUTPUT_INVALID")]
    [InlineData(
        "an unknown outcome",
        """{"outcome":"maybe","fromMs":40,"toMs":120,"evidence":"The right panel vanishes."}""",
        null,
        "MODEL_OUTPUT_INVALID"
    )]
    [InlineData("an empty reply", "", null, "MODEL_OUTPUT_INVALID")]
    [InlineData("a filtered reply", "{", "content_filter", "MODEL_REFUSED")]
    [InlineData("a filtered verdict", null, "content_filter", "MODEL_REFUSED")]
    public async Task Reports_a_reply_as_a_model_answer_and_deletes_the_upload(
        string kind,
        string? answer,
        string? incomplete,
        string code
    )
    {
        var offline = new OfflineProvider(
            new() { Answer = (object?)answer ?? OfflineProvider.Defect(), Incomplete = incomplete }
        );

        var error = await Assert.ThrowsAsync<AgentException>(() => Review(offline.Native));

        Assert.NotEmpty(kind);
        Assert.Equal(
            (
                code,
                code == "MODEL_REFUSED"
                    ? "Video review: the model refused the request."
                    : "Video review: the model returned no complete verdict."
            ),
            (error.Code, error.Message)
        );
        Assert.Equal(OfflineProvider.Sequence, offline.Requests);
    }

    [Fact]
    public async Task Names_a_missing_API_key_instead_of_a_clip_that_was_never_sent()
    {
        var before = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
        Environment.SetEnvironmentVariable("OPENAI_API_KEY", null);
        try
        {
            var offline = new OfflineProvider();

            var error = await Assert.ThrowsAsync<AgentException>(() =>
                Review(offline.Native with { Provider = OpenAIProvider.Create(new OpenAIOptions(), offline) })
            );

            Assert.Equal(
                ("MODEL_UNAVAILABLE", "Video upload failed: OPENAI_API_KEY is not set, so no request was sent."),
                (error.Code, error.Message)
            );
            Assert.Empty(offline.Requests);
        }
        finally
        {
            Environment.SetEnvironmentVariable("OPENAI_API_KEY", before);
        }
    }

    [Fact]
    public async Task Reports_an_incomplete_review_and_still_attempts_cleanup()
    {
        var offline = new OfflineProvider(new() { Incomplete = "max_output_tokens", Deleted = false });

        var error = await Assert.ThrowsAsync<AgentException>(() => Review(offline.Native));

        Assert.StartsWith(
            "Video review: the model stopped before finishing. Video upload deletion was not confirmed",
            error.Message,
            StringComparison.Ordinal
        );
        Assert.Equal(OfflineProvider.Sequence, offline.Requests);
    }

    [Theory]
    [InlineData(503, "Video upload failed.")]
    [InlineData(200, "Video upload failed (HTTP 200).")]
    [InlineData(500, "Video upload failed (HTTP 500).")]
    public async Task Identifies_a_possibly_stored_upload_without_asking_the_model(int status, string failure)
    {
        var offline = new OfflineProvider(new() { Fail = "/v1/files", Status = status });

        var error = await Assert.ThrowsAsync<AgentException>(() => Review(offline.Native));

        var filename = Assert.Single(offline.Filenames);
        Assert.Matches(@"\Acomparison-[0-9a-f-]{36}\.mp4\z", filename);
        Assert.Equal(
            ("MODEL_PROVIDER_FAILED", $"{failure} Submitted filename {filename}."),
            (error.Code, error.Message)
        );
        Assert.Equal(OfflineProvider.Sequence.Take(1), offline.Requests);
    }

    [Fact]
    public async Task Identifies_each_unconfirmed_deletion_even_when_the_provider_renames_concurrent_uploads_alike()
    {
        const string Filename = "private-provider-name.mp4";
        OfflineProvider[] runs =
        [
            new(
                new()
                {
                    Id = "file-first",
                    Filename = Filename,
                    Deleted = false,
                }
            ),
            new(
                new()
                {
                    Id = "file-second",
                    Filename = Filename,
                    DeleteId = "another-file",
                }
            ),
            new(new() { Fail = "/v1/files/" + OfflineProvider.FileId }),
        ];

        var errors = await Task.WhenAll(
            runs.Select(run => Assert.ThrowsAsync<AgentException>(() => Review(run.Native)))
        );

        Assert.Equal(runs.Length, runs.SelectMany(run => run.Filenames).Distinct().Count());
        foreach (var (run, error) in runs.Zip(errors))
        {
            Assert.Equal(["POST /v1/files", "POST /v1/responses", "DELETE /v1/files/" + run.Id], run.Requests);
            var filename = Assert.Single(run.Filenames);
            Assert.Matches(@"\Acomparison-[0-9a-f-]{36}\.mp4\z", filename);
            var digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(run.Id)));
            Assert.Equal(
                (
                    "MODEL_PROVIDER_FAILED",
                    $"Video upload deletion was not confirmed. Submitted filename {filename}. File ID SHA-256 {digest}. The review answered defect from 40 to 120 ms: The right panel vanishes."
                ),
                (error.Code, error.Message)
            );
        }
    }

    [Fact]
    public async Task Reports_both_failures_if_the_provider_rejects_review_and_does_not_confirm_deletion()
    {
        var offline = new OfflineProvider(new() { Fail = "/v1/responses", Deleted = false });

        var error = await Assert.ThrowsAsync<AgentException>(() => Review(offline.Native));

        Assert.StartsWith(
            "Video review failed (HTTP 503). Video upload deletion was not confirmed",
            error.Message,
            StringComparison.Ordinal
        );
        Assert.Equal(OfflineProvider.Sequence, offline.Requests);
    }

    [Fact]
    public async Task Refuses_blank_instructions_before_any_media_is_prepared()
    {
        var offline = new OfflineProvider();
        foreach (var native in new[] { offline.Native with { Prompt = " " }, offline.Native with { Model = " " } })
        {
            var error = await Assert.ThrowsAsync<TestException>(() => Review(native));
            Assert.Contains("model, prompt", error.Message, StringComparison.Ordinal);
        }

        Assert.Empty(_prepared);
        Assert.Empty(offline.Requests);
    }
}

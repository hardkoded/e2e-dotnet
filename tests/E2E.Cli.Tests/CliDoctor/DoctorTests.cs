// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Reports;

namespace E2E.Cli.Tests.CliDoctor;

/// <summary>
/// <c>describe('doctor')</c> of upstream <c>tests/unit/cli-doctor.test.ts</c>: <see cref="Doctor.RunAsync"/> in process, for what the CLI
/// cannot show without waiting out the engine budget. The target's engine checks until aborted, then settles 200 ms later, marking
/// <c>closed</c>, as upstream's <c>slowProject</c> does since engine contract v2 removed the transport it once closed (#3246); the config
/// is handed in code (<see cref="DoctorOptions.RawConfig"/>).
/// </summary>
public sealed class DoctorTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("e2e-doctor-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    /// <summary>A project whose one target's engine checks until aborted, then settles 200 ms later, marking <c>closed</c>.</summary>
    private DoctorOptions Slow(TimeSpan? timeout = null, TaskCompletionSource? entered = null)
    {
        var marker = Path.Combine(_dir, "closed");
        var slow = E2E.Engine.EngineManifest.DefineEngine(
            new EngineSpec
            {
                AppIdentity = (_, _) => "test-app",
                Name = "slow",
                Version = "1.0.0",
                Platform = "web",
                Observe = (_, _) =>
                    Task.FromResult(
                        new EngineSnapshot(
                            new SemanticNode(new NodeRef("root", ""), "root"),
                            new ViewportSize { Width = 1, Height = 1 }
                        )
                    ),
                Doctor = async info =>
                {
                    entered?.TrySetResult();
                    // Upstream settles 200 ms after the abort, then resolves with no findings.
                    try
                    {
                        await Task.Delay(Timeout.Infinite, info.Signal).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        await Task.Delay(200).ConfigureAwait(false);
                        await File.WriteAllTextAsync(marker, "").ConfigureAwait(false);
                    }

                    return [];
                },
            }
        );
        return new DoctorOptions
        {
            Version = "0.0.0",
            Cwd = _dir,
            Env = new Dictionary<string, string?>(),
            Notice = (_, _) => { },
            EngineTimeout = timeout,
            Targets = ["slow"],
            RawConfig = E2EConfig.Default(_dir).WithTarget("slow", slow),
        };
    }

    [Fact]
    public async Task Waits_for_a_cancelled_engine_to_settle_before_it_reports()
    {
        using var interrupt = new CancellationTokenSource();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = entered.Task.ContinueWith(
            _ => interrupt.CancelAfter(TimeSpan.FromMilliseconds(200)),
            TaskScheduler.Default
        );
        var report = await Doctor.RunAsync(Slow(entered: entered), interrupt.Token);
        Assert.True(File.Exists(Path.Combine(_dir, "closed")));
        var check = report.Checks.First(check => check.Target == "slow");
        Assert.Equal(("engine", DoctorStatus.Fail, "CANCELLED"), (check.Id, check.Status, check.Code));
    }

    [Fact]
    public async Task Fails_an_engine_that_outlives_its_budget_as_ENGINE_FAILURE_after_it_settled()
    {
        var report = await Doctor.RunAsync(Slow(TimeSpan.FromMilliseconds(100)), CancellationToken.None);
        Assert.True(File.Exists(Path.Combine(_dir, "closed")));
        var check = report.Checks.First(check => check.Target == "slow");
        Assert.Equal(
            ("engine", DoctorStatus.Fail, "ENGINE_FAILURE", "engine \"slow\" did not finish its checks within 100ms"),
            (check.Id, check.Status, check.Code, check.Message)
        );
        Assert.Contains(
            "1 check failed - fix the ✗ items above and re-run e2e doctor",
            Doctor.FormatDoctorReport(report),
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Instructs_the_user_to_repair_or_remove_an_unreadable_stored_OAuth_file_before_signing_in()
    {
        var configHome = Path.Combine(_dir, "cfg");
        Directory.CreateDirectory(Path.Combine(configHome, "e2e"));
        await File.WriteAllTextAsync(Path.Combine(configHome, "e2e", "oauth.json"), "{not-json");
        var config = Path.Combine(_dir, E2EConfig.FileName);
        await File.WriteAllTextAsync(
            config,
            """{ "agents": { "oauth": { "provider": "chatgpt", "model": "gpt-6-luna" } } }"""
        );

        var report = await Doctor.RunAsync(
            new DoctorOptions
            {
                Version = "0.0.0",
                Cwd = _dir,
                Env = new Dictionary<string, string?> { ["XDG_CONFIG_HOME"] = configHome },
                Notice = (_, _) => { },
                CreateEngine = (_, _) => throw new InvalidOperationException("no engine is checked here"),
            },
            CancellationToken.None
        );

        var check = report.Checks.First(check => check.Agent == "oauth");
        Assert.Equal((DoctorStatus.Fail, "MODEL_UNAVAILABLE"), (check.Status, check.Code));
        Assert.Matches(
            @"oauth\.json is not valid JSON; repair or remove the credentials file, then run `e2e login openai`",
            check.Message
        );
    }
}

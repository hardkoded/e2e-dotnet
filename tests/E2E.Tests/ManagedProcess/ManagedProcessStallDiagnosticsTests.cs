// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using ManagedProcessUnderTest = E2E.ManagedProcess;

namespace E2E.Tests.ManagedProcess;

/// <summary>
/// The stall diagnostics of upstream's <c>describe('ManagedProcess stall diagnostics')</c>. The port's tests wait out a real budget where
/// upstream moves a fake clock past it, so the budgets are two seconds, and the two notice tests wait for the half-way mark of ten.
/// </summary>
public sealed class ManagedProcessStallDiagnosticsTests : IDisposable
{
    private static readonly string Log = Path.Combine("out", "services.log");
    private readonly string _dir = Directory.CreateTempSubdirectory("e2e-stall-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    /// <summary>A budget of two seconds: the test lets the child print, then waits out the budget.</summary>
    private static CommandConfig Stalled(
        string[] args,
        string? log = null,
        TimeSpan? startupTimeout = null,
        IReadOnlyDictionary<string, string>? env = null,
        IReadOnlyList<string>? inheritEnv = null
    ) =>
        AppProgram.Command(
            args,
            startupTimeout ?? TimeSpan.FromSeconds(2),
            TimeSpan.FromSeconds(1),
            log,
            env: env,
            inheritEnv: inheritEnv
        );

    /// <summary>A server that answers every probe with a 503, where upstream's tests probe a port nothing listens on: a refused connection to a closed port takes seconds on Windows.</summary>
    private static TestServer NotReady() => new(_ => Task.FromResult<int?>(503));

    private async Task<EngineException> FailureOf(ManagedProcessUnderTest app, string? printed = null)
    {
        var pending = Assert.ThrowsAsync<EngineException>(() => app.StartAsync());
        if (printed is not null)
        {
            await AppProgram.Logged(Path.Combine(_dir, Log), printed);
        }

        var failure = await pending;
        Assert.Equal("APP_UNREACHABLE", failure.Code);
        return failure;
    }

    [Fact]
    public async Task Ends_a_readiness_timeout_with_the_lines_the_process_appended_controls_stripped_earlier_runs_left_out()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "out"));
        await File.WriteAllTextAsync(Path.Combine(_dir, Log), "from an earlier run\n");
        await using var notReady = NotReady();
        var app = new ManagedProcessUnderTest(
            "target \"web\" command",
            Stalled(["print", "stay", "booting", "\u001b[32mlistening soon\u001b[0m", ""], Log),
            _dir,
            new Readiness(notReady.Url)
        );
        var failure = await FailureOf(app, "listening soon");
        Assert.Equal(
            $"target \"web\" command was not reachable at {notReady.Url} within 2000 ms\noutput in {Log} since target \"web\" command started:\n  booting\n  listening soon",
            failure.Message
        );
        await app.StopAsync();
    }

    [Fact]
    public async Task Ends_an_early_exit_with_the_same_tail()
    {
        await using var notReady = NotReady();
        var app = new ManagedProcessUnderTest(
            "target \"web\" command",
            Stalled(["print", "1", "migrations pending", "fatal: database \"app\" does not exist"], Log),
            _dir,
            new Readiness(notReady.Url)
        );
        var failure = await Assert.ThrowsAsync<EngineException>(() => app.StartAsync());
        Assert.Equal("APP_UNREACHABLE", failure.Code);
        Assert.Equal(
            $"target \"web\" command exited with code 1 before becoming ready\noutput in {Log} since target \"web\" command started:\n  migrations pending\n  fatal: database \"app\" does not exist",
            failure.Message
        );
    }

    [Fact]
    public async Task Ends_a_waitForExit_timeout_with_the_tail_and_a_budget_under_10_s_never_narrates_progress()
    {
        var notices = new List<string>();
        var app = new ManagedProcessUnderTest(
            "service \"compose\"",
            Stalled(["print", "stay", " Image postgres:16.4-alpine Pulling ", " Image redis:7-alpine Pulling "], Log),
            _dir,
            Readiness.WaitForExit,
            new ManagedProcessHooks { Notice = (message, _) => notices.Add(message) }
        );
        var failure = await FailureOf(app, "redis");
        Assert.Equal(
            $"service \"compose\" did not exit within 2000 ms\noutput in {Log} since service \"compose\" started:\n   Image postgres:16.4-alpine Pulling\n   Image redis:7-alpine Pulling",
            failure.Message
        );
        Assert.Empty(notices);
    }

    /// <summary>The app prints each line as its own line, so the quote's lines are the lines printed.</summary>
    private static string[] Printed(IEnumerable<string> lines) => ["print", "stay", .. lines];

    private ManagedProcessUnderTest Compose(string[] args, IReadOnlyDictionary<string, string>? env = null) =>
        new("service \"compose\"", Stalled(args, Log, env: env), _dir, Readiness.WaitForExit);

    [Fact]
    public async Task Quotes_the_last_20_lines_of_a_log_longer_than_one_read_colors_and_carriage_returns_stripped()
    {
        var lines = Enumerable.Range(1, 1_500).Select(i => $"line {i:D4} {new string('x', 60)}").ToArray();
        var failure = await FailureOf(Compose(["print-numbered", "1500"]), lines[^1]);
        Assert.Equal(lines.TakeLast(20).Select(line => "  " + line), failure.Message.Split('\n').Skip(2));
    }

    [Fact]
    public async Task Quotes_no_more_than_4096_characters_of_long_lines_always_whole_ones_and_cuts_a_longer_last_line()
    {
        var lines = Enumerable.Range(0, 10).Select(i => i + new string('y', 999)).ToArray();
        var wide = await FailureOf(Compose(Printed(lines)), lines[^1]);
        Assert.Equal(lines.TakeLast(4).Select(line => "  " + line), wide.Message.Split('\n').Skip(2));

        File.Delete(Path.Combine(_dir, Log));
        var single = await FailureOf(Compose(Printed([new string('z', 5_000)])), new string('z', 5_000));
        Assert.Equal(["  " + new string('z', 4_095) + "…"], single.Message.Split('\n').Skip(2));
    }

    [Fact]
    public async Task Redacts_a_secret_the_run_registered_and_leaves_other_environment_values_and_the_raw_log_as_printed()
    {
        var key = "-----BEGIN PRIVATE KEY-----\nMIIEvQIBADANBgkqhkiG9w0BAQEFAASC\n-----END PRIVATE KEY-----";
        var withdraw = Secrecy.ShareLaunchSecrets([
            Secret.Create("TOKEN", "token-value-0001"),
            Secret.Create("KEY", key),
        ]);
        try
        {
            string[] lines = [.. key.Split('\n'), "token=\u001b[1mtoken-\u001b[0mvalue-0001 region=eu-west-1"];
            var app = Compose(Printed(lines), new Dictionary<string, string> { ["REGION"] = "eu-west-1" });
            var failure = await FailureOf(app, "eu-west-1");
            Assert.Equal(
                ["  <secret:KEY>", "  token=<secret:TOKEN> region=eu-west-1"],
                failure.Message.Split('\n').Skip(2)
            );
            Assert.Contains(
                key.Replace("\n", Environment.NewLine, StringComparison.Ordinal),
                await File.ReadAllTextAsync(Path.Combine(_dir, Log)),
                StringComparison.Ordinal
            );
        }
        finally
        {
            withdraw();
        }
    }

    [Fact]
    public async Task Points_at_log_when_the_command_has_none()
    {
        var app = new ManagedProcessUnderTest(
            "service \"compose\"",
            Stalled(["print", "stay", "lost without a log"]),
            _dir,
            Readiness.WaitForExit
        );
        var failure = await FailureOf(app);
        Assert.Equal(
            "service \"compose\" did not exit within 2000 ms\nset log on this command to keep its output",
            failure.Message
        );
        Assert.False(Directory.Exists(Path.Combine(_dir, "out")));
    }

    [Fact]
    public async Task Narrates_once_at_half_the_budget_while_the_wait_goes_on()
    {
        // The wait is clocked in real time, so the test reads when the notice came instead of sampling at fixed moments.
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var notices = new List<(string Message, TimeSpan At)>();
        var app = new ManagedProcessUnderTest(
            "service \"compose\"",
            Stalled(["idle"], Log, TimeSpan.FromSeconds(10)),
            _dir,
            Readiness.WaitForExit,
            new ManagedProcessHooks
            {
                Notice = (message, _) =>
                {
                    lock (notices)
                    {
                        notices.Add((message, clock.Elapsed));
                    }
                },
            }
        );
        var failure = await Assert.ThrowsAsync<EngineException>(() => app.StartAsync());
        Assert.Equal("APP_UNREACHABLE", failure.Code);
        Assert.Contains("did not exit within 10000 ms", failure.Message, StringComparison.Ordinal);
        lock (notices)
        {
            var notice = Assert.Single(notices);
            // The notice names the seconds it came after, rounded: a loaded runner that runs it late says 6s or 7s for the 5s the half mark is.
            var named = System.Text.RegularExpressions.Regex.Match(
                notice.Message,
                @"^service ""compose"" still starting after (\d+)s: waiting for it to exit; log: (.*)\z",
                System.Text.RegularExpressions.RegexOptions.Singleline,
                TimeSpan.FromSeconds(5)
            );
            Assert.True(named.Success, notice.Message);
            Assert.Equal(Log, named.Groups[2].Value);
            Assert.InRange(int.Parse(named.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture), 5, 7);

            // At the half mark itself, not at the next 250 ms tick, and not before it.
            Assert.InRange(notice.At, TimeSpan.FromSeconds(4.95), TimeSpan.FromSeconds(7));
        }
    }

    [Fact]
    public async Task Names_the_URL_it_waits_for_on_a_readyUrl_command()
    {
        var notices = new List<string>();
        await using var notReady = NotReady();
        var app = new ManagedProcessUnderTest(
            "target \"web\" command",
            Stalled(["idle"], startupTimeout: TimeSpan.FromSeconds(10)),
            _dir,
            new Readiness(notReady.Url),
            new ManagedProcessHooks
            {
                Notice = (message, _) =>
                {
                    lock (notices)
                    {
                        notices.Add(message);
                    }
                },
            }
        );
        var failure = await Assert.ThrowsAsync<EngineException>(() => app.StartAsync());
        Assert.Equal("APP_UNREACHABLE", failure.Code);
        lock (notices)
        {
            // The notice names the seconds elapsed, rounded: a loaded runner wakes the wait late and reads 6s or 7s where upstream reads 5s.
            var notice = Assert.Single(notices);
            Assert.Matches(
                $"^target \"web\" command still starting after [567]s: waiting for {System.Text.RegularExpressions.Regex.Escape(notReady.Url)}\\z",
                notice
            );
        }
    }
}

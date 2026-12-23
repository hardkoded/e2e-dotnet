// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Formats.Tar;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Mobile;

namespace E2E.Argent.Mobile.Tests.Provider;

/// <summary>
/// Ports <c>packages/argent-cloud/tests/unit/provider.test.ts</c>, whose tests sit outside any <c>describe</c>: <c>ArgentDevices</c>
/// against a fake <c>argent-cloud</c> that records its arguments and answers like one whose machine has a booted iPhone.
/// </summary>
public sealed class ProviderTests : IDisposable
{
    // An argent-cloud that records its arguments and answers like one whose machine has a booted iPhone.
    private const string Fake = """
        #!/bin/sh
        echo "$*" >>"$FAKE_CALLS"
        echo "$ARGENT_CLOUD_SESSION $ARGENT_CLOUD_API_KEY" >>"$FAKE_CALLS.env"
        echo "$ARGENT_CLOUD_CLIENT" >>"$FAKE_CALLS.client"
        case "$1 $2" in
          "login ") [ -z "$FAKE_LOGIN_FAILS" ] || { echo "error: key $ARGENT_CLOUD_API_KEY refused" >&2; exit 1; }; echo "Logged in." ;;
          "logout ") [ -z "$FAKE_LOGOUT_FAILS" ] || exit 1 ;;
          "acquire "*) echo '{"lease_id":"l1","platform":"ios","machine_id":"m1","held_here":true}' ;;
          "install-shims --dir") echo "install-shims ran" >>"${3%/*}/shims.log"
            # Its plutil, which the lease's plutil runs off macOS: plists here are JSON already.
            mkdir -p "$3" && printf '#!/bin/sh\nexec cat "$5"\n' >"$3/plutil" && chmod +x "$3/plutil" ;;
          "reverse start") [ -n "$FAKE_REVERSE_OK" ] || { echo "error: reverse refused" >&2; exit 1; } ;;
          "simctl list") [ -z "$FAKE_TRUNCATED_STATE" ] || { d=$(echo "$FAKE_TRUNCATED_STATE"/e2e-argent-*)/argent-xcodebuild-x; mkdir "$d" && printf '{"pid":' >"$d/state.json"; }
            echo '{"devices":{"com.apple.CoreSimulator.SimRuntime.iOS-26-0":[{"udid":"U1","name":"'"$FAKE_SIMULATOR"'","state":"Booted"}]}}' ;;
        esac
        """;

    private static readonly string Version = AgentDeviceVersion.Pinned;

    private readonly string _root = Directory.CreateTempSubdirectory("argent-provider-").FullName;
    private readonly string _client;
    private readonly string _calls;
    private readonly FakeArgentDaemon _daemon;
    private readonly Dictionary<string, string> _runnerSha256 = new(ArgentDevices.RunnerSha256);
    private StubHttpHandler _http;
    private Func<string> _packagedClient = static () =>
        throw new InvalidOperationException("There is no argent-cloud build for this test");

    public ProviderTests()
    {
        _client = Path.Combine(_root, "bin", "argent-cloud");
        _calls = Path.Combine(_root, "calls");
        Directory.CreateDirectory(Path.GetDirectoryName(_client)!);

        // The script's lines are the file's own: the raw string above keeps its indentation out of them.
        File.WriteAllText(_client, Fake.Replace("\r", "") + "\n");
        File.SetUnixFileMode(_client, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        File.WriteAllText(_calls, "");
        _daemon = new FakeArgentDaemon(_calls);
        _http = new StubHttpHandler(static () => throw new HttpRequestException("fetch failed"));

        // agent-device's runner, as a previous run left it in the cache: no test downloads it unless it removes this.
        Directory.CreateDirectory(Path.Combine(Cache(), $"runner-{Version}", "Runner.app"));
        File.WriteAllText(Path.Combine(Cache(), $"runner-{Version}", "Runner.app", "Info.plist"), "");
    }

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
    }

    private ArgentDevices Argent(ArgentDevicesOptions? options = null) =>
        new(
            options,
            new ArgentDevicesHost
            {
                Daemon = _daemon,
                Http = new HttpClient(_http),
                RunnerSha256 = _runnerSha256,
                LeaseRoot = _root,
                PackagedClient = (_, _) => Task.FromResult(_packagedClient()),
            }
        );

    private string Cache() =>
        Path.Combine(_root, OperatingSystem.IsMacOS() ? Path.Combine("Library", "Caches") : ".cache", "e2e-argent");

    private DeviceRequest Request(
        Action<Dictionary<string, string?>>? env = null,
        MobilePlatform platform = MobilePlatform.Ios,
        string? agentDeviceVersion = null,
        string? appPath = null,
        int slot = 0,
        Action<string>? log = null
    )
    {
        var variables = new Dictionary<string, string?>
        {
            ["ARGENT_CLOUD_API_KEY"] = "key",
            ["PATH"] = Environment.GetEnvironmentVariable("PATH"),
            ["HOME"] = _root,
            ["XDG_CACHE_HOME"] = "",
            ["ARGENT_CLOUD_BIN"] = _client,
            ["FAKE_CALLS"] = _calls,
            ["FAKE_SIMULATOR"] = "iPhone 17",
        };
        env?.Invoke(variables);
        return new DeviceRequest
        {
            Platform = platform,
            RunId = "run-a",
            TargetName = "ios",
            Slot = slot,
            Slots = 1,
            AgentDeviceVersion = agentDeviceVersion ?? Version,
            ProjectRoot = _root,
            AppPath = appPath,
            Env = variables,
            Log = log ?? (static _ => { }),
        };
    }

    private static DeviceReleaseContext Release() =>
        new()
        {
            RunId = "run-a",
            TargetName = "ios",
            Env = new Dictionary<string, string?>(),
            Log = static _ => { },
        };

    private async Task<string[]> RecordedAsync() =>
        (await File.ReadAllLinesAsync(_calls)).Where(static line => line.Length > 0).ToArray();

    private string[] LeaseDirs() =>
        Directory
            .EnumerateDirectories(_root)
            .Select(static entry => Path.GetFileName(entry))
            .Where(static name => name.StartsWith("e2e-argent-", StringComparison.Ordinal))
            .ToArray();

    private static string? KeptLogs(List<string> lines) =>
        lines
            .Select(static line =>
                Regex.Match(line, @"diagnostic logs in (\S+)", RegexOptions.None, TimeSpan.FromSeconds(1))
            )
            .FirstOrDefault(static match => match.Success)
            ?.Groups[1]
            .Value;

    public static TheoryData<string, string?, string?, string?> Refusals =>
        new()
        {
            { "no API key", null, "ARGENT_CLOUD_API_KEY", "" },
            { "an Android target", "android", null, null },
            { "another agent-device version", "version", null, null },
            { "a missing build", "build", null, null },
            { "no argent-cloud", null, "ARGENT_CLOUD_BIN", "/nonexistent/argent-cloud" },
            { "a directory as argent-cloud", null, "ARGENT_CLOUD_BIN", "." },
            { "a DEVELOPER_DIR without Xcode", null, "DEVELOPER_DIR", "/nonexistent/Developer" },
        };

    [Theory]
    [MemberData(nameof(Refusals))]
    public async Task RefusesAsAConfigurationErrorBeforeCallingArgentCloud(
        string _,
        string? special,
        string? variable,
        string? value
    )
    {
        var request = Request(
            env =>
            {
                if (variable is not null)
                {
                    env[variable] = value;
                }
                if (special == "android")
                {
                    env["PATH"] = "/nonexistent";
                }
            },
            platform: special == "android" ? MobilePlatform.Android : MobilePlatform.Ios,
            agentDeviceVersion: special == "version" ? "0.0.1" : null,
            appPath: special == "build" ? "/nonexistent/App.app" : null
        );

        var error = await Assert.ThrowsAsync<ConfigurationException>(() =>
            Argent().AcquireAsync(request, CancellationToken.None)
        );

        Assert.Equal("INVALID_CONFIG", error.Code);
        Assert.Empty(await RecordedAsync());
        Assert.Empty(LeaseDirs());
    }

    public static TheoryData<ArgentDevicesOptions> BadOptions =>
        new()
        {
            new ArgentDevicesOptions { AcquireTimeout = 0 },
            new ArgentDevicesOptions { ReversePorts = [70_000] },
            new ArgentDevicesOptions { Device = " " },
            new ArgentDevicesOptions { ArgentCloud = " " },
            new ArgentDevicesOptions { ApiLevel = 0 },
        };

    [Theory]
    [MemberData(nameof(BadOptions))]
    public void RefusesAnOptionAsAConfigurationError(ArgentDevicesOptions options)
    {
        var error = Assert.Throws<ConfigurationException>(() => Argent(options));

        Assert.Equal("INVALID_CONFIG", error.Code);
    }

    [Fact]
    public async Task RefusesApiLevelOnAnIosTargetAsAConfigurationError()
    {
        var error = await Assert.ThrowsAsync<ConfigurationException>(() =>
            Argent(new ArgentDevicesOptions { ApiLevel = 36 }).AcquireAsync(Request(), CancellationToken.None)
        );

        Assert.Equal("INVALID_CONFIG", error.Code);
        Assert.Matches("apiLevel is for Android", error.Message);
        Assert.Empty(await RecordedAsync());
        Assert.Empty(LeaseDirs());
    }

    [Fact]
    public async Task LogsOutStopsTheSessionDaemonAndRemovesTheLeaseWhenAcquireFailsAfterLoginWithNoLogsToKeepBeforeTheShimsRan()
    {
        var log = new List<string>();

        await Assert.ThrowsAsync<ConfigurationException>(() =>
            Argent(new ArgentDevicesOptions { Device = "iPhone 99" })
                .AcquireAsync(Request(log: log.Add), CancellationToken.None)
        );

        var made = await RecordedAsync();
        Assert.Equal(["login", "acquire --timeout 600 --json"], made[..2]);
        Assert.Equal(["logout", "daemon stop"], made[^2..]);
        Assert.Empty(LeaseDirs());
        Assert.Null(KeptLogs(log));
    }

    [Fact]
    public async Task MakesNoLogoutWhenLoginFailedStillStopsTheSessionDaemonAndLeavesTheApiKeyOutOfTheError()
    {
        var request = Request(env =>
        {
            env["FAKE_LOGIN_FAILS"] = "1";
            env["ARGENT_CLOUD_API_KEY"] = "secret-key";
        });

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Argent().AcquireAsync(request, CancellationToken.None)
        );

        Assert.Matches(
            new Regex(
                @"argent-cloud login failed: error: key \[ARGENT_CLOUD_API_KEY\] refused",
                RegexOptions.None,
                TimeSpan.FromSeconds(1)
            ),
            error.Message
        );
        Assert.DoesNotContain("secret-key", error.ToString());
        Assert.Equal(["login", "daemon stop"], await RecordedAsync());
        Assert.Empty(LeaseDirs());
    }

    [Fact]
    public async Task StillStopsTheSessionDaemonWhenLogoutFailsAndHandsTheLeaseToItsWatchdogAtOnce()
    {
        var request = Request(env => env["FAKE_LOGOUT_FAILS"] = "1");

        var error = await Assert.ThrowsAnyAsync<Exception>(() =>
            Argent(new ArgentDevicesOptions { Device = "iPhone 99" }).AcquireAsync(request, CancellationToken.None)
        );

        Assert.Contains("argent-cloud logout failed", error.ToString());
        Assert.Equal(["logout", "daemon stop"], (await RecordedAsync())[^2..]);
        var dir = Assert.Single(LeaseDirs());
        Assert.Contains(
            "unreleased",
            Directory
                .EnumerateFileSystemEntries(Path.Combine(_root, dir))
                .Select(static entry => Path.GetFileName(entry))
        );
    }

    [Fact]
    public async Task LogsOutWhenARunnerShimLeftATruncatedStateFileInTheLease()
    {
        var request = Request(env => env["FAKE_TRUNCATED_STATE"] = _root);

        await Assert.ThrowsAsync<ConfigurationException>(() =>
            Argent(new ArgentDevicesOptions { Device = "iPhone 99" }).AcquireAsync(request, CancellationToken.None)
        );

        Assert.Equal(["logout", "daemon stop"], (await RecordedAsync())[^2..]);
    }

    [Fact]
    public async Task NamesItselfToArgentCloudWithItsPackageVersion()
    {
        await Assert.ThrowsAsync<ConfigurationException>(() =>
            Argent(new ArgentDevicesOptions { Device = "iPhone 99" }).AcquireAsync(Request(), CancellationToken.None)
        );

        var clients = (await File.ReadAllLinesAsync($"{_calls}.client"))
            .Where(static line => line.Length > 0)
            .ToHashSet();
        Assert.Equal([$"e2e-argent/{ArgentDevices.PackageVersion()}"], clients);
    }

    [Fact]
    public async Task RunsAnArgentCloudBinPathRelativeToTheProjectRoot()
    {
        await Assert.ThrowsAsync<ConfigurationException>(() =>
            Argent(new ArgentDevicesOptions { Device = "iPhone 99" })
                .AcquireAsync(Request(env => env["ARGENT_CLOUD_BIN"] = "bin/argent-cloud"), CancellationToken.None)
        );

        Assert.Equal("login", (await RecordedAsync())[0]);
    }

    [Fact]
    public async Task RunsTheArgentCloudPackagesClientInPlaceWhenArgentCloudBinIsBlank()
    {
        _packagedClient = () => _client;

        // No argent-cloud on PATH counts: only the packaged client can run the fake.
        await Assert.ThrowsAsync<ConfigurationException>(() =>
            Argent(new ArgentDevicesOptions { Device = "iPhone 99" })
                .AcquireAsync(
                    Request(env =>
                    {
                        env["ARGENT_CLOUD_BIN"] = " ";
                        env["PATH"] = "/usr/bin:/bin";
                    }),
                    CancellationToken.None
                )
        );

        Assert.Equal("login", (await RecordedAsync())[0]);
    }

    [Fact]
    public async Task RefusesAMachineTheArgentCloudPackageHasNoClientForAsAConfigurationErrorBeforeLeasing()
    {
        var error = await Assert.ThrowsAsync<ConfigurationException>(() =>
            Argent().AcquireAsync(Request(env => env["ARGENT_CLOUD_BIN"] = null), CancellationToken.None)
        );

        Assert.Equal("INVALID_CONFIG", error.Code);
        Assert.Matches(new Regex("no argent-cloud build", RegexOptions.None, TimeSpan.FromSeconds(1)), error.Message);
        Assert.Empty(await RecordedAsync());
        Assert.Empty(LeaseDirs());
    }

    [Fact]
    public async Task SaysHowToGetPastAFirstRunThatCannotReachGithubComBeforeLeasing()
    {
        Directory.Delete(Path.Combine(Cache(), $"runner-{Version}"), recursive: true);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Argent().AcquireAsync(Request(), CancellationToken.None)
        );

        Assert.Matches(
            new Regex(
                @"fetch failed\. .*release-assets\.githubusercontent\.com.*#troubleshooting",
                RegexOptions.None,
                TimeSpan.FromSeconds(1)
            ),
            error.Message
        );
        Assert.Empty(await RecordedAsync());
        Assert.Empty(LeaseDirs());
    }

    [Fact]
    public async Task RunsArgentCloudInTheLeaseSessionWithTheResolvedKeyOverArgentCloudNamesInTheRunEnvironment()
    {
        var request = Request(env =>
        {
            env["ARGENT_CLOUD_SESSION"] = "shared";
            env["ARGENT_CLOUD_API_KEY"] = " key ";
        });

        await Assert.ThrowsAsync<ConfigurationException>(() =>
            Argent(new ArgentDevicesOptions { Device = "iPhone 99" }).AcquireAsync(request, CancellationToken.None)
        );

        var used = (await File.ReadAllLinesAsync($"{_calls}.env")).Where(static line => line.Length > 0).ToHashSet();
        var only = Assert.Single(used);
        Assert.Matches(new Regex(@"^e2e-[0-9a-f]{12} key\z", RegexOptions.None, TimeSpan.FromSeconds(1)), only);
    }

    [Fact]
    public async Task RejectsARunnerArchiveThatDoesNotMatchTheReleaseSha256BeforeLeasingAndDoesNotCacheIt()
    {
        Directory.Delete(Path.Combine(Cache(), $"runner-{Version}"), recursive: true);
        _http = new StubHttpHandler(static () =>
            new HttpResponseMessage { Content = new StringContent("not the runner") }
        );

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Argent().AcquireAsync(Request(), CancellationToken.None)
        );

        Assert.Matches(
            new Regex("does not match the runner sha256 pinned", RegexOptions.None, TimeSpan.FromSeconds(1)),
            error.Message
        );
        Assert.Equal(1, _http.Requests);
        Assert.Empty(await RecordedAsync());
        Assert.Empty(LeaseDirs());
        Assert.DoesNotContain(Directory.EnumerateFileSystemEntries(Cache()), static entry =>
            Path.GetFileName(entry).Contains("runner-", StringComparison.Ordinal)
        );
    }

    /// <summary>A runner archive as agent-device publishes one, pinned for the pinned agent-device until the test ends.</summary>
    private async Task StubRunnerReleaseAsync()
    {
        var staged = Path.Combine(_root, "staged");
        Directory.CreateDirectory(Path.Combine(staged, $"agent-device-ios-runner-{Version}.app"));
        await File.WriteAllTextAsync(Path.Combine(staged, $"agent-device-ios-runner-{Version}.app", "Info.plist"), "");
        using var buffer = new MemoryStream();
        await using (var gzip = new GZipStream(buffer, CompressionLevel.Fastest, leaveOpen: true))
        {
            await TarFile.CreateFromDirectoryAsync(staged, gzip, includeBaseDirectory: false);
        }

        var archive = buffer.ToArray();
        _runnerSha256[Version] = Convert.ToHexStringLower(SHA256.HashData(archive));
        _http = new StubHttpHandler(() => new HttpResponseMessage { Content = new ByteArrayContent(archive) });
    }

    [Fact]
    public async Task PinsTheSha256OfTheRunnerOfEveryAgentDeviceItAccepts()
    {
        await Task.CompletedTask;

        Assert.Matches(
            new Regex("^[0-9a-f]{64}\\z", RegexOptions.None, TimeSpan.FromSeconds(1)),
            ArgentDevices.RunnerSha256[Version]
        );
    }

    [Fact]
    public async Task DownloadsTheRunnerIntoACacheThatDoesNotExistYetWithArgentCloudBinSet()
    {
        Directory.Delete(Cache(), recursive: true);
        await StubRunnerReleaseAsync();

        await Assert.ThrowsAsync<ConfigurationException>(() =>
            Argent(new ArgentDevicesOptions { Device = "iPhone 99" }).AcquireAsync(Request(), CancellationToken.None)
        );

        Assert.True(File.Exists(Path.Combine(Cache(), $"runner-{Version}", "Runner.app", "Info.plist")));
    }

    [Fact]
    public async Task DownloadsTheRunnerAgainOverOneLeftWithoutItsInfoPlist()
    {
        File.Delete(Path.Combine(Cache(), $"runner-{Version}", "Runner.app", "Info.plist"));
        await StubRunnerReleaseAsync();

        await Assert.ThrowsAsync<ConfigurationException>(() =>
            Argent(new ArgentDevicesOptions { Device = "iPhone 99" }).AcquireAsync(Request(), CancellationToken.None)
        );

        Assert.Equal(1, _http.Requests);
        Assert.True(File.Exists(Path.Combine(Cache(), $"runner-{Version}", "Runner.app", "Info.plist")));
    }

    [Fact]
    public async Task LeavesARunnerAnotherProcessPublishedWhileItWaitedForTheCacheLock()
    {
        var app = Path.Combine(Cache(), $"runner-{Version}", "Runner.app");
        File.Delete(Path.Combine(app, "Info.plist"));
        await File.WriteAllTextAsync(Path.Combine(app, "being published"), "");
        var lockFile = $"{Path.GetDirectoryName(app)}.lock";

        // Held by a process on another host, so it is taken over only after going untouched for 10 s.
        await File.WriteAllTextAsync(lockFile, "another-host 1 holder");
        await StubRunnerReleaseAsync();
        var acquired = Argent(new ArgentDevicesOptions { Device = "iPhone 99" })
            .AcquireAsync(Request(), CancellationToken.None);
        await Task.Delay(500);

        // Untouched while the other process holds the lock; it then finishes publishing its runner and lets go.
        Assert.True(File.Exists(Path.Combine(app, "being published")));
        await File.WriteAllTextAsync(Path.Combine(app, "Info.plist"), "published elsewhere");
        File.Delete(lockFile);
        await Assert.ThrowsAsync<ConfigurationException>(() => acquired);

        Assert.Equal("published elsewhere", await File.ReadAllTextAsync(Path.Combine(app, "Info.plist")));
    }

    [Fact]
    public async Task DownloadsTheRunnerOnceForLeasesThatStartTogetherOnAColdCache()
    {
        Directory.Delete(Cache(), recursive: true);
        await StubRunnerReleaseAsync();
        var provider = Argent(new ArgentDevicesOptions { Device = "iPhone 99" });

        var results = await Task.WhenAll(
            Settled(provider.AcquireAsync(Request(), CancellationToken.None)),
            Settled(provider.AcquireAsync(Request(slot: 1), CancellationToken.None))
        );

        Assert.Equal(["rejected", "rejected"], results);
        Assert.Equal(1, _http.Requests);
    }

    private static async Task<string> Settled(Task<DeviceLease> task)
    {
        try
        {
            await task;
            return "fulfilled";
        }
        catch (Exception)
        {
            return "rejected";
        }
    }

    [Fact]
    public async Task KeepsTheLogsOfALeaseThatFailedAfterItsShimsRanReadableByThisUserOnly()
    {
        var log = new List<string>();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Argent(new ArgentDevicesOptions { ReversePorts = [8081] })
                .AcquireAsync(Request(log: log.Add), CancellationToken.None)
        );

        Assert.Contains("reverse refused", error.Message);
        var kept = KeptLogs(log);
        Assert.NotNull(kept);
        Assert.Contains("install-shims ran", await File.ReadAllTextAsync(Path.Combine(kept, "shims.log")));
        Assert.Equal(
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute,
            File.GetUnixFileMode(Path.GetDirectoryName(kept)!)
        );
        Assert.Equal(["logout", "daemon stop"], (await RecordedAsync())[^2..]);
    }

    [Fact]
    public async Task InstallsTheBuildOnTheLeasedSimulatorOpensTheReversePortsAndOnReleaseStopsTheDaemonLogsOutAndRemovesTheLease()
    {
        var app = Path.Combine(_root, "HelloApp.app");
        Directory.CreateDirectory(app);
        await File.WriteAllTextAsync(Path.Combine(app, "Info.plist"), "{\"CFBundleIdentifier\":\"dev.e2e.hello\"}");
        var provider = Argent(new ArgentDevicesOptions { ReversePorts = [8081] });

        var lease = await provider.AcquireAsync(
            Request(env => env["FAKE_REVERSE_OK"] = "1", appPath: app),
            CancellationToken.None
        );

        var dir = Assert.Single(LeaseDirs());
        Assert.Matches(new Regex("^e2e-", RegexOptions.None, TimeSpan.FromSeconds(1)), lease.Id);
        Assert.Equal(
            JsonNode.Parse($"{{\"stateDir\":\"{Path.Combine(_root, dir, "state")}\"}}")!.ToJsonString(),
            lease.Client!.ToJsonString()
        );
        Assert.Equal("U1", lease.DeviceId);
        Assert.Equal("dev.e2e.hello", lease.InstalledApp);
        Assert.Contains("reverse start U1 8081", await RecordedAsync());
        Assert.Contains($"simctl install U1 {app}", await RecordedAsync());

        // The shell shims start the client by this path, so it must be named argent-cloud whatever ARGENT_CLOUD_BIN is called.
        var clientLink = Path.Combine(_root, dir, "argent-cloud");
        var (request, environment) = Assert.Single(_daemon.Started);
        Assert.Equal(new DriverRequest(Path.Combine(_root, dir, "state"), MobilePlatform.Ios, "U1"), request);
        Assert.Equal(clientLink, environment["ARGENT_CLOUD_BIN"]);
        Assert.Equal(
            Path.GetFullPath(_client),
            new FileInfo(clientLink).ResolveLinkTarget(returnFinalTarget: true)!.FullName
        );

        await provider.ReleaseAsync(lease, Release(), CancellationToken.None);

        Assert.Equal([Path.Combine(_root, dir, "state")], _daemon.Stopped);
        Assert.Equal(["agent-device daemon stop", "logout", "daemon stop"], (await RecordedAsync())[^3..]);
        Assert.Empty(LeaseDirs());
    }

    [DllImport("libc")]
    private static extern uint umask(uint mask);

    [Fact]
    public async Task CreatesItsCachePrivateToThisUserUnderAUmaskThatLetsTheGroupWrite()
    {
        Directory.Delete(Cache(), recursive: true);

        // No runner download: the cache is made before it.
        var previous = umask(0b000_010);
        try
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                Argent().AcquireAsync(Request(), CancellationToken.None)
            );
        }
        finally
        {
            umask(previous);
        }

        Assert.Equal(
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute,
            File.GetUnixFileMode(Cache())
        );

        // A cache an earlier version left group-writable is made private too.
        File.SetUnixFileMode(Cache(), (UnixFileMode)Convert.ToInt32("775", 8));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Argent().AcquireAsync(Request(), CancellationToken.None)
        );
        Assert.Equal(
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute,
            File.GetUnixFileMode(Cache())
        );
    }

    // On a Mac the cache is in ~/Library/Caches, whatever XDG_CACHE_HOME says.
    [LinuxOnlyFact]
    public async Task KeepsItsDownloadsInTheRunEnvironmentsXdgCacheHome()
    {
        var xdg = Path.Combine(_root, "xdg");

        // The runner is fetched into the run's cache, and the error says which one to copy.
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Argent().AcquireAsync(Request(env => env["XDG_CACHE_HOME"] = xdg), CancellationToken.None)
        );

        Assert.Contains($"copy {Path.Combine(xdg, "e2e-argent", "runner-*")} from", error.Message);
    }
}

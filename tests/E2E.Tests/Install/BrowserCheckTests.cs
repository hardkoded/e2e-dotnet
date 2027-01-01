// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text.Json;
using E2E.Engine;

namespace E2E.Tests.Install;

/// <summary><c>describe('browserCheck')</c> of upstream <c>install.test.ts</c>; the message names <c>e2e install</c>, the port's installer.</summary>
public sealed class BrowserCheckTests
{
    private static readonly Dictionary<string, string?> NoEnv = [];

    [Fact]
    public async Task Passes_an_installed_browser_warns_of_a_first_run_download_and_reports_nothing_it_cannot_tell()
    {
        Assert.Equal(
            [new EngineDoctorCheck("browser", EngineDoctorStatus.Pass, "chromium is installed")],
            await WebEngineAdapter.BrowserCheckAsync(BrowserName.Chromium, NoEnv, false, false, _ => true)
        );
        Assert.Equal(
            [
                new EngineDoctorCheck(
                    "browser",
                    EngineDoctorStatus.Warn,
                    "firefox is not installed; the first run downloads it, or run \"e2e install firefox\" now"
                ),
            ],
            await WebEngineAdapter.BrowserCheckAsync(BrowserName.Firefox, NoEnv, false, false, _ => false)
        );
        Assert.Empty(await WebEngineAdapter.BrowserCheckAsync(BrowserName.Chromium, NoEnv, false, false, _ => null));
    }

    [Fact]
    public async Task Fails_a_headed_check_on_Linux_without_a_display_server()
    {
        if (OperatingSystem.IsWindows())
        {
            return; // Skipped: a Unix socket file.
        }

        var runtime = Directory.CreateTempSubdirectory("e2e-wl-").FullName;
        try
        {
            Task<IReadOnlyList<EngineDoctorCheck>> Check(Dictionary<string, string?> display) =>
                WebEngineAdapter.BrowserCheckAsync(
                    BrowserName.Chromium,
                    display,
                    true,
                    false,
                    _ => true,
                    OSPlatform.Linux,
                    1000,
                    CancellationToken.None
                );
            EngineDoctorCheck[] noDisplay =
            [
                new(
                    "browser",
                    EngineDoctorStatus.Fail,
                    "headed chromium needs a display server on Linux, but DISPLAY and WAYLAND_DISPLAY are unset; run headless or under xvfb-run"
                ),
            ];
            EngineDoctorCheck[] installed = [new("browser", EngineDoctorStatus.Pass, "chromium is installed")];
            Assert.Equal(noDisplay, await Check(new() { ["DISPLAY"] = "" }));
            Assert.Equal(installed, await Check(new() { ["WAYLAND_DISPLAY"] = "wayland-0" }));
            var path = Path.Combine(runtime, "wayland-0");
            await File.WriteAllTextAsync(path, "", CancellationToken.None);
            Assert.Equal(noDisplay, await Check(new() { ["XDG_RUNTIME_DIR"] = runtime }));
            File.Delete(path);
            using var server = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            server.Bind(new UnixDomainSocketEndPoint(path));
            server.Listen();
            Assert.Equal(installed, await Check(new() { ["XDG_RUNTIME_DIR"] = runtime }));
        }
        finally
        {
            Directory.Delete(runtime, recursive: true);
        }
    }

    [Fact]
    public async Task Fails_a_Linux_Chromium_whose_sandbox_cannot_start_only_when_the_sandbox_is_on()
    {
        if (OperatingSystem.IsWindows())
        {
            return; // Skipped: a shell script stands in for Chromium.
        }

        using var cache = FakeChromium.Write(
            "echo '[1:1:FATAL:zygote_host_impl_linux.cc(145)] No usable sandbox!' >&2\nexit 133"
        );

        var refused = Assert.Single(await cache.CheckAsync(sandbox: true, CancellationToken.None));
        Assert.Equal(EngineDoctorStatus.Fail, refused.Status);
        Assert.Contains("Set WebEngineOptions.ChromiumSandbox to false", refused.Message, StringComparison.Ordinal);
        Assert.Equal(
            [new EngineDoctorCheck("browser", EngineDoctorStatus.Pass, "chromium is installed")],
            await cache.CheckAsync(sandbox: false, CancellationToken.None)
        );
    }

    [Fact]
    public async Task Stops_the_Chromium_sandbox_probe_when_doctor_is_interrupted()
    {
        if (OperatingSystem.IsWindows())
        {
            return; // Skipped: a shell script stands in for Chromium.
        }

        using var cache = FakeChromium.Write("touch \"$0.started\"\nexec sleep 30");
        using var interrupted = CancellationTokenSource.CreateLinkedTokenSource(CancellationToken.None);

        var check = cache.CheckAsync(sandbox: true, interrupted.Token);
        var waited = Stopwatch.StartNew();
        while (!File.Exists(cache.Executable + ".started"))
        {
            Assert.True(waited.Elapsed < TimeSpan.FromSeconds(10), "the probe never started");
            await Task.Delay(20, CancellationToken.None);
        }

        await interrupted.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            check.WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None)
        );
    }

    /// <summary>A browser cache whose headless shell is a shell script, as upstream's <c>browserArchive</c> downloads one.</summary>
    private sealed class FakeChromium : IDisposable
    {
        private readonly string _cache = Directory.CreateTempSubdirectory("e2e-fake-chromium-").FullName;

        public string Executable { get; private set; } = "";

        public static FakeChromium Write(string script)
        {
            var fake = new FakeChromium();
            using var browsers = JsonDocument.Parse(
                File.ReadAllText(Path.Combine(AppContext.BaseDirectory, ".playwright", "package", "browsers.json"))
            );
            var revision = browsers
                .RootElement.GetProperty("browsers")
                .EnumerateArray()
                .First(browser => browser.GetProperty("name").GetString() == "chromium-headless-shell")
                .GetProperty("revision")
                .GetString();
            var directory = Directory
                .CreateDirectory(
                    Path.Combine(fake._cache, "chromium_headless_shell-" + revision, "chrome-headless-shell-linux64")
                )
                .FullName;
            fake.Executable = Path.Combine(directory, "chrome-headless-shell");
            File.WriteAllText(fake.Executable, "#!/bin/sh\n" + script + "\n");
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(fake.Executable, UnixFileMode.UserRead | UnixFileMode.UserExecute);
            }

            return fake;
        }

        public Task<IReadOnlyList<EngineDoctorCheck>> CheckAsync(bool sandbox, CancellationToken cancellationToken) =>
            WebEngineAdapter.BrowserCheckAsync(
                BrowserName.Chromium,
                new Dictionary<string, string?> { ["PLAYWRIGHT_BROWSERS_PATH"] = _cache },
                false,
                sandbox,
                _ => true,
                OSPlatform.Linux,
                1000,
                cancellationToken
            );

        public void Dispose() => Directory.Delete(_cache, recursive: true);
    }
}

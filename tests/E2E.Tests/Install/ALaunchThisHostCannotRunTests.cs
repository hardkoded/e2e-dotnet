// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.InteropServices;
using E2E.Engine;

namespace E2E.Tests.Install;

/// <summary>
/// <c>describe('a launch this host cannot run')</c> of upstream <c>packages/web/tests/unit/install.test.ts</c>, with the host seams
/// upstream's <c>onHost</c> patches into <c>process.platform</c> and <c>process.getuid</c>.
/// </summary>
public sealed class ALaunchThisHostCannotRunTests
{
    [Theory]
    [InlineData(
        "headed firefox",
        BrowserName.Firefox,
        true,
        null,
        501,
        "headed mode is not supported on local firefox; run headless or use browser: \"chromium\""
    )]
    [InlineData(
        "headed webkit",
        BrowserName.Webkit,
        true,
        null,
        501,
        "headed mode is not supported on local webkit; run headless or use browser: \"chromium\""
    )]
    [InlineData(
        "webkit as root on Linux",
        BrowserName.Webkit,
        false,
        "linux",
        0,
        "Linux WebKit cannot run as root; run an unprivileged user"
    )]
    public async Task Refuses_in_the_run_and_in_doctor_before_any_download(
        string label,
        BrowserName browser,
        bool headed,
        string? platform,
        int uid,
        string message
    )
    {
        var hostPlatform = platform is null ? BrowserConnection.CurrentPlatform() : PlatformOf(platform);
        var installed = new List<(BrowserName Name, bool Headed)>();
        var engine = WebDefinition.DefineWebEngine(
            new WebEngineOptions { BrowserName = browser, Headless = !headed },
            options => new WebEngineAdapter(options)
            {
                HostPlatform = hostPlatform,
                HostUid = uid,
                EnsureBrowser = (name, launchingHeaded, _) =>
                {
                    installed.Add((name, launchingHeaded));
                    return Task.CompletedTask;
                },
            }
        );

        var refused = await Assert.ThrowsAsync<ConfigurationException>(() =>
            Launch.LaunchAsync(
                engine,
                new LaunchOptions
                {
                    App = new LaunchApp { Url = "http://127.0.0.1" },
                    Headed = headed,
                }
            )
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", refused.Code);
        Assert.True(message == refused.Message, $"{label}: expected {message}, got {refused.Message}");
        Assert.Equal(
            [new EngineDoctorCheck("browser", EngineDoctorStatus.Fail, message)],
            await WebEngineAdapter.BrowserCheckAsync(
                browser,
                new Dictionary<string, string?>(),
                headed,
                false,
                platform: hostPlatform,
                uid: uid
            )
        );
        var doctor = new WebEngineAdapter(new WebEngineOptions { BrowserName = browser, Headless = !headed })
        {
            HostPlatform = hostPlatform,
            HostUid = uid,
        };
        Assert.Equal(
            [new EngineDoctorCheck("browser", EngineDoctorStatus.Fail, message)],
            await doctor.DoctorAsync(
                new EngineDoctorInfo
                {
                    TargetName = "web",
                    ProjectRoot = Directory.GetCurrentDirectory(),
                    App = new EngineAppInfo(),
                    Env = new Dictionary<string, string?>(),
                    Headed = headed,
                    OnEvent = _ => { },
                },
                CancellationToken.None
            )
        );
        Assert.Empty(installed);
    }

    private static OSPlatform PlatformOf(string platform) =>
        platform switch
        {
            "linux" => OSPlatform.Linux,
            "darwin" => OSPlatform.OSX,
            "win32" => OSPlatform.Windows,
            _ => throw new ArgumentOutOfRangeException(nameof(platform), platform, "unknown host platform"),
        };
}

// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using E2E.Engine;

namespace E2E.Tests.Install;

/// <summary><c>describe('installBrowsers')</c> of upstream <c>packages/web/tests/unit/install.test.ts</c>, over a fake Playwright CLI.</summary>
[Collection(BrowserCollection.Name)]
public sealed class InstallBrowsersTests
{
    [Theory]
    [InlineData("TLS inspection", "Error: unable to verify the first certificate", "NODE_USE_SYSTEM_CA=1")]
    [InlineData("expired TLS certificate", "Error: certificate has expired", "check your system clock")]
    [InlineData("disk full", "Error: ENOSPC: no space left on device", "PLAYWRIGHT_BROWSERS_PATH")]
    [InlineData("locked cache", "Error: EPERM: operation not permitted", "check write permissions")]
    [InlineData("network error without proxy", "Error: getaddrinfo ENOTFOUND", "PLAYWRIGHT_DOWNLOAD_HOST")]
    public async Task Adds_a_targeted_fix_for_failures(string label, string printed, string expected)
    {
        var error = await Assert.ThrowsAsync<EngineException>(() =>
            WebEngineAdapter.InstallBrowserAsync((BrowserName.Chromium, false), (_, output) =>
            {
                output.Append(printed);
                return 1;
            })
        );
        Assert.Equal("BROWSER_INSTALL_FAILED", error.Code);
        Assert.True(error.Message.Contains(expected, StringComparison.Ordinal), label + ": " + error.Message);
        Assert.Contains("verify with \"e2e doctor\"", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Upstream's <c>refuses E2E_DOWNLOAD_HOST=%s in the install and in doctor</c>, in part: doctor, and only a value that is no HTTP URL.</summary>
    [Theory]
    [InlineData("mirror.corp.example")]
    [InlineData("ftp://hunter2@mirror.corp.example")]
    public async Task Partial_refuses_E2E_DOWNLOAD_HOST_in_doctor_without_echoing_it(string configured)
    {
        var check = Assert.Single(
            await WebEngineAdapter.BrowserCheckAsync(
                BrowserName.Chromium,
                new Dictionary<string, string?> { ["PLAYWRIGHT_DOWNLOAD_HOST"] = configured },
                false,
                false,
                _ => false,
                cancellationToken: CancellationToken.None
            )
        );
        Assert.Equal(EngineDoctorStatus.Fail, check.Status);
        Assert.StartsWith("PLAYWRIGHT_DOWNLOAD_HOST must be an http", check.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("hunter2", check.Message, StringComparison.Ordinal);
    }

    /// <summary>.NET-only: <c>e2e install</c> runs Playwright's own CLI, so its hint is a line after that output.</summary>
    [Fact]
    public void Says_how_to_fix_a_failed_install_command()
    {
        var stderr = new StringWriter();
        var code = WebEngine.RunInstallCommand(["install", "--with-deps", "chromium"], stderr, (_, output) =>
        {
            output.Append("Error: Installation process exited with code: 100");
            return 1;
        });
        Assert.Equal(1, code);
        Assert.Contains(
            "the install failed; fix the package manager error; run \"e2e install --with-deps chromium\" again",
            stderr.ToString(),
            StringComparison.Ordinal
        );
    }

    /// <summary>.NET-only: the port reads the cause from what the driver prints, so the run through the real driver is checked.</summary>
    [Fact]
    public void Reads_what_the_driver_prints()
    {
        var output = new StringBuilder();
        Assert.Equal(0, WebEngineAdapter.RunPlaywrightCapturing(["--version"], output));
        Assert.Contains("Version", output.ToString(), StringComparison.Ordinal);
    }
}

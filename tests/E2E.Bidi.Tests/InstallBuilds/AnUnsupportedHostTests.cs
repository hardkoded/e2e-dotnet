// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Bidi.Install;

namespace E2E.Bidi.Tests.InstallBuilds;

/// <summary>Ported from <c>describe('an unsupported host')</c> in upstream's <c>packages/bidi/tests/unit/install-builds.test.ts</c>.</summary>
[Collection(Support.InstallCollection.Name)]
public sealed class AnUnsupportedHostTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("e2e-bidi-builds-").FullName;

    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public async Task Fails_doctor_and_refuses_to_install_with_INVALID_CONFIG()
    {
        // Upstream redefines process.platform; this sets the seam that stands in for it.
        BrowserInstall.PlatformOverride = "freebsd";
        try
        {
            var env = new Dictionary<string, string?>
            {
                ["E2E_BIDI_BROWSERS_PATH"] = Path.Combine(_root, "unsupported"),
            };
            var described = BrowserInstall.DescribeBrowser(BrowserName.Firefox, false, env);
            Assert.Equal("fail", described.Status);
            Assert.Contains("no pinned build for freebsd", described.Message);
            Assert.Null(BrowserInstall.InstalledExecutable(BrowserName.Firefox, false, env));
            var error = await Assert.ThrowsAsync<ConfigurationException>(() =>
                BrowserInstall.EnsureBrowserAsync(BrowserName.Firefox, false, new InstallOptions(env, _ => { }))
            );
            Assert.Equal("INVALID_CONFIG", error.Code);
        }
        finally
        {
            BrowserInstall.PlatformOverride = null;
        }
    }
}

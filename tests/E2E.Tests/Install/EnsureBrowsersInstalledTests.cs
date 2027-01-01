// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.Install;

// The install reads and sets PLAYWRIGHT_SKIP_BROWSER_GC on the process, so these tests run apart from the Chromium tests.
[Collection(BrowserCollection.Name)]
public sealed class EnsureBrowsersInstalledTests
{
    private const string SkipBrowserGc = "PLAYWRIGHT_SKIP_BROWSER_GC";

    [Fact]
    public void Does_not_collect_the_browsers_the_declared_cache_holds()
    {
        // The run spawns the install with the cache it was pointed at, and that
        // command removes every revision no installed Playwright declares. Those
        // revisions belong to the other tools sharing that cache.
        Assert.Equal("1", InstallEnvironment(userValue: null));
    }

    [Fact]
    public void Keeps_a_browser_collection_the_caller_asked_for()
    {
        Assert.Equal("0", InstallEnvironment(userValue: "0"));
    }

    [Fact]
    public void Asks_for_the_shell_only_on_a_headless_chromium_run()
    {
        // The assertion the install runs on: a headless chromium run launches the
        // shell, so `--only-shell` keeps the full build out of its download. A headed
        // run launches the full build, and so does a browser that has no shell.
        Assert.Equal(["--only-shell", "chromium"], WebEngineAdapter.InstallArgs([BrowserName.Chromium], headed: false));
        Assert.Equal(["chromium"], WebEngineAdapter.InstallArgs([BrowserName.Chromium], headed: true));
        Assert.Equal(["firefox"], WebEngineAdapter.InstallArgs([BrowserName.Firefox], headed: false));
        Assert.Equal(
            ["--only-shell", "chromium", "firefox"],
            WebEngineAdapter.InstallArgs([BrowserName.Chromium, BrowserName.Firefox], headed: false)
        );
    }

    [Fact]
    public void Passes_the_run_mode_to_the_installer()
    {
        // The port hands the installer the mode as its arguments: a headed run asks for the full build.
        string[] seen = [];
        WebEngineAdapter.RunChromiumInstall(headed: true, args =>
        {
            seen = args;
            return 0;
        });
        Assert.Equal(["install", "chromium"], seen);
    }

    /// <summary>Upstream's <c>resolves a relative E2E_BROWSERS_PATH</c>, over the driver's variable, which is the port's browser cache.</summary>
    [Fact]
    public async Task Resolves_a_relative_PLAYWRIGHT_BROWSERS_PATH_against_the_project_root_where_the_test_workers_run()
    {
        const string Variable = "PLAYWRIGHT_BROWSERS_PATH";
        var project = Directory.CreateTempSubdirectory("e2e-project-").FullName;
        var other = Directory.CreateTempSubdirectory("e2e-other-project-").FullName;
        var previous = Environment.GetEnvironmentVariable(Variable);
        Environment.SetEnvironmentVariable(Variable, "browsers");
        var skipped = Environment.GetEnvironmentVariable(WebEngineAdapter.SkipInstallVariable);
        Environment.SetEnvironmentVariable(WebEngineAdapter.SkipInstallVariable, null);
        try
        {
            var engine = new WebEngineAdapter(new WebEngineOptions { Headless = true })
            {
                // The real once-per-process cache, over a fake installer.
                EnsureBrowser = (name, headed, cancellationToken) =>
                    WebEngineAdapter.EnsureBrowserAsync(
                        name,
                        headed,
                        _ =>
                        {
                            InstallHeadlessShell(Environment.GetEnvironmentVariable(Variable)!);
                            return Task.CompletedTask;
                        },
                        cancellationToken
                    ),
            };
            await engine.ProvisionAsync(project, headed: false, CancellationToken.None);
            Assert.Single(Directory.GetDirectories(Path.Combine(project, "browsers")));
            Assert.Equal(
                [new EngineDoctorCheck("browser", EngineDoctorStatus.Pass, "chromium is installed")],
                await engine.DoctorAsync(Info(project, Variable), CancellationToken.None)
            );

            // .NET-only: the path lives on the process, so a second project in it must still resolve its own.
            await engine.ProvisionAsync(other, headed: false, CancellationToken.None);
            Assert.Equal(Path.Combine(other, "browsers"), Environment.GetEnvironmentVariable(Variable));
            Assert.Single(Directory.GetDirectories(Path.Combine(other, "browsers")));
        }
        finally
        {
            Environment.SetEnvironmentVariable(Variable, previous);
            Environment.SetEnvironmentVariable(WebEngineAdapter.SkipInstallVariable, skipped);
            Directory.Delete(project, recursive: true);
            Directory.Delete(other, recursive: true);
        }
    }

    private static EngineDoctorInfo Info(string project, string variable) =>
        new()
        {
            TargetName = "web",
            ProjectRoot = project,
            App = new EngineAppInfo(),
            Env = new Dictionary<string, string?> { [variable] = Environment.GetEnvironmentVariable(variable) },
            Headed = false,
            OnEvent = _ => { },
        };

    /// <summary>Marks the driver's headless shell installed in <paramref name="cache"/>, as an install leaves it.</summary>
    private static void InstallHeadlessShell(string cache)
    {
        using var browsers = System.Text.Json.JsonDocument.Parse(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, ".playwright", "package", "browsers.json"))
        );
        var revision = browsers
            .RootElement.GetProperty("browsers")
            .EnumerateArray()
            .First(browser => browser.GetProperty("name").GetString() == "chromium-headless-shell")
            .GetProperty("revision")
            .GetString();
        var directory = Directory.CreateDirectory(Path.Combine(cache, "chromium_headless_shell-" + revision));
        File.WriteAllText(Path.Combine(directory.FullName, "INSTALLATION_COMPLETE"), "");
    }

    /// <summary>Runs the install with a fake installer and returns the PLAYWRIGHT_SKIP_BROWSER_GC it saw.</summary>
    private static string? InstallEnvironment(string? userValue)
    {
        var previous = Environment.GetEnvironmentVariable(SkipBrowserGc);
        Environment.SetEnvironmentVariable(SkipBrowserGc, userValue);
        try
        {
            string? seen = null;
            WebEngineAdapter.RunChromiumInstall(headed: false, _ =>
            {
                seen = Environment.GetEnvironmentVariable(SkipBrowserGc);
                return 0;
            });
            return seen;
        }
        finally
        {
            Environment.SetEnvironmentVariable(SkipBrowserGc, previous);
        }
    }
}

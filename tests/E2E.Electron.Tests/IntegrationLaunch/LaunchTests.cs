// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.RegularExpressions;
using E2E.Engine;
using static E2E.Electron.Tests.IntegrationLaunch.LaunchTestHelpers;

namespace E2E.Electron.Tests.IntegrationLaunch;

/// <summary>What the engine does when it starts the binary, below the public API. .NET-only: upstream's <c>describe('opening the app')</c> is ported in <c>AppLifecycle/OpeningTheAppTests</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class LaunchTests : IAsyncDisposable
{
    private const string Loaded = LaunchApp.Loaded;
    private readonly LaunchApp _launch = new();

    public ValueTask DisposeAsync() => _launch.DisposeAsync();

    [Fact]
    public async Task Gives_the_first_window_nearly_all_of_the_launchs_time_keeping_only_a_moment_to_say_why_it_failed()
    {
        var app = _launch.AppWith($$"""app.whenReady().then(() => setTimeout(() => { {{Loaded}}; }, 2500));""");
        await app.LaunchAsync(TimeSpan.FromSeconds(4));
        Assert.Single(app.Windows.Open());
    }

    [Fact]
    public async Task Names_the_OS_window_of_a_windows_own_page_and_none_for_a_view_inside_it_which_a_native_key_would_miss()
    {
        var app = _launch.AppWith(
            """
            app.whenReady().then(() => {
              const window = new BrowserWindow({ show: false });
              const view = new WebContentsView();
              window.contentView.addChildView(view);
              window.loadURL('data:text/html,<title>Host</title>');
              view.webContents.loadURL('data:text/html,<title>View</title>');
            });
            """
        );
        await app.LaunchAsync();
        await PollAsync(
            async () =>
                string.Join(
                    "|",
                    (await Task.WhenAll(app.Windows.Open().Select(window => window.Page.TitleAsync()))).OrderBy(
                        title => title,
                        StringComparer.Ordinal
                    )
                ),
            "Host|View"
        );
        var ids = new Dictionary<string, string?>();
        foreach (var window in app.Windows.Open())
        {
            ids[await window.Page.TitleAsync()] = await app.App.OsWindowIdAsync(window.Page);
        }

        Assert.Matches(@"\A\d+\z", ids["Host"]!);
        Assert.Null(ids["View"]);
    }

    [Fact]
    public async Task Says_the_binary_could_not_be_started()
    {
        var launched = _launch.AppWith("app.quit();");
        var app = new AppProcess(ElectronOptionsResolver.Resolve(null), new E2E.Electron.Windows(), new DialogRouter());
        var setup = launched.Setup with { Executable = Path.Combine(launched.Directory, "no-such-binary") };
        var failure = await FailureOfAsync(() => app.LaunchAsync(setup, Operation(TimeSpan.FromSeconds(5))));
        Assert.Equal("ENGINE_FAILURE", Assert.IsAssignableFrom<E2EException>(failure).Code);
        Assert.Matches(@"could not launch .*no-such-binary with \.: spawn .* ENOENT", failure!.Message);
    }
}

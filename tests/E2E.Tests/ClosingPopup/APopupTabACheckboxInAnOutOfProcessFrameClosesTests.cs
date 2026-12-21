// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using static E2E.Tests.ClosingPopup.ClosingPopupPage;

namespace E2E.Tests.ClosingPopup;

/// <summary>Upstream's <c>describe('a popup tab a checkbox in an out-of-process frame closes')</c> of <c>closing-popup.test.ts</c>.</summary>
[Collection(BrowserCollection.Name)]
public sealed class APopupTabACheckboxInAnOutOfProcessFrameClosesTests : IAsyncLifetime
{
    private TinySite _site = null!;
    private RemoteChrome _chrome = null!;

    public async Task InitializeAsync()
    {
        _site = await TinySite.StartAsync(
            async context =>
            {
                var port = context.Request.LocalEndPoint.Port;
                var pages = new Dictionary<string, string>
                {
                    ["/opener"] =
                        """<!doctype html><button onclick="window.open('/framed', '_blank')">Open framed</button>""",
                    ["/framed"] = $"""<!doctype html><iframe src="http://localhost:{port}/box"></iframe>""",
                    ["/box"] = """
                        <!doctype html>
                        <label><input type="checkbox" onchange="top.close()">Framed done</label>
                        <label><input type="checkbox" onclick="event.preventDefault(); top.close()">Framed refuse</label>
                        """,
                };
                await TinySite.RespondAsync(
                    context,
                    pages.GetValueOrDefault(context.Request.Url!.AbsolutePath, "not found")
                );
            },
            extraHosts: ["localhost"]
        );
        _chrome = await RemoteChrome.LaunchAsync(["--site-per-process"]);
    }

    public async Task DisposeAsync()
    {
        try
        {
            await _chrome.DisposeAsync();
        }
        finally
        {
            _site.Dispose();
        }
    }

    [Fact]
    public async Task Treats_a_check_whose_change_closes_the_popup_tab_from_the_frame_as_done_and_fails_one_whose_box_refuses_the_click()
    {
        await using var session = await StartSessionAsync(
            _site,
            new WebConnectOptions { CdpEndpoint = _ => Task.FromResult<CdpTarget>(_chrome.Endpoint) }
        );
        await session.Screen.NavigateAsync("/opener");
        for (var run = 0; run < 5; run++)
        {
            var framed = await OpenAsync(session, "Open framed");
            await framed
                .Members<WebScreenMembers>()
                .FrameLocator("iframe")
                .GetByRole("checkbox", "Framed done")
                .CheckAsync();
            Assert.True(1 == await ScreenCountAsync(session), $"run {run}");
        }

        var popup = await OpenAsync(session, "Open framed");
        Assert.Equal(
            "ACTION_FAILED",
            await FailureCodeAsync(() =>
                popup
                    .Members<WebScreenMembers>()
                    .FrameLocator("iframe")
                    .GetByRole("checkbox", "Framed refuse")
                    .CheckAsync()
            )
        );
    }
}

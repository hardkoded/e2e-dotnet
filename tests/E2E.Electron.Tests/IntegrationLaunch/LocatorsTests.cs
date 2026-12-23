// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using static E2E.Electron.Tests.IntegrationLaunch.LaunchTestHelpers;

namespace E2E.Electron.Tests.IntegrationLaunch;

/// <summary>Ported from <c>describe('locators')</c> in upstream's <c>packages/electron/tests/integration/locators.test.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class LocatorsTests : IAsyncDisposable
{
    private readonly LaunchApp _launch = new();

    public ValueTask DisposeAsync() => _launch.DisposeAsync();

    [Fact]
    public async Task Answers_a_test_on_a_local_file_outside_the_app_refuses_the_agent_there_and_leaves_the_file_out_of_the_trace()
    {
        // The app is its directory; `outside.html` sits beside it, and `__dirname` names both from the main script.
        var app = _launch.AppWith(
            """
            const fs = require('fs');
            const path = require('path');
            const outside = path.join(__dirname, '..', path.basename(__dirname) + '-outside.html');
            fs.writeFileSync(outside, '<title>Outside</title><h1>Outside heading</h1>');
            fs.writeFileSync(path.join(__dirname, 'index.html'), '<title>Inside</title><h1>Inside heading</h1>');
            app.whenReady().then(async () => {
              await new BrowserWindow({ show: false }).loadFile(path.join(__dirname, 'index.html'));
              await new BrowserWindow({ show: false }).loadFile(outside);
            });
            """
        );
        var outsideFile = app.Directory + "-outside.html";
        try
        {
            await app.LaunchAsync();
            var traced = new List<EngineSnapshot>();
            var surface = new ElectronSurface(ElectronOptionsResolver.Resolve(null), app.App, app.Windows, app.Dialogs)
            {
                AttemptForTest = new EngineAttemptContext
                {
                    AttemptId = "attempt",
                    ArtifactsDir = Path.Combine(app.Directory, "artifacts"),
                    ResolveSecret = (_, _) => throw new InvalidOperationException("no secrets in this test"),
                    AppLog = _ => { },
                    Navigation = _ => { },
                    Environment = _ => { },
                    Screen = traced.Add,
                },
            };
            var call = Operation(TimeSpan.FromSeconds(20));
            await PollValueAsync(() => app.Windows.Open().Count, 2);
            var screens = await surface.ScreensAsync(call);
            var (inside, outside) = (screens[0], screens[1]);

            async Task<string?> Headings(EngineScreen screen, OperationOrigin origin)
            {
                var nodes = await surface.LocateAsync(
                    LocatorExpression.ForRole("heading", null, new RoleOptions()),
                    call with
                    {
                        Origin = origin,
                        Screen = screen.Id,
                    }
                );
                return string.Join(",", nodes.Select(node => node.Name));
            }

            await PollAsync(() => Headings(outside, OperationOrigin.Test), "Outside heading");
            var refused = await Assert.ThrowsAsync<ConfigurationException>(() =>
                Headings(outside, OperationOrigin.Agent)
            );
            Assert.Equal("POLICY_DENIED", refused.Code);
            await PollAsync(() => Headings(inside, OperationOrigin.Agent), "Inside heading");

            var trace = string.Join(
                "\n",
                traced.Select(snapshot => System.Text.Json.JsonSerializer.Serialize(snapshot))
            );
            Assert.Contains("Inside heading", trace, StringComparison.Ordinal);
            Assert.DoesNotContain("Outside heading", trace, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(outsideFile);
        }
    }
}

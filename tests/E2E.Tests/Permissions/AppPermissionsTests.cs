// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using Microsoft.Playwright;

namespace E2E.Tests.Permissions;

/// <summary>
/// A web target's <c>app.permissions</c> in a real browser: headless Chromium refuses the clipboard to a page unless the target grants it,
/// and a grant holds on every context the attempt opens. Upstream drives the engine hooks as the attempt executor does; the port starts
/// an <see cref="E2ESession"/> with the target's permissions, the way the fixture does.
/// </summary>
public sealed class AppPermissionsTests
{
    [Fact]
    public Task Gives_every_page_the_clipboard_the_target_grants_after_a_restart_and_a_context_reset_too() =>
        WithBrowserAsync(
            new Dictionary<string, AppPermissionState>
            {
                ["clipboard-read"] = AppPermissionState.Grant,
                ["clipboard-write"] = AppPermissionState.Grant,
            },
            async session =>
            {
                Assert.Equal("first", await CopyAsync(session, "first"));
                await session.App.RestartAsync();
                Assert.Equal("second", await CopyAsync(session, "second"));
                await session.Context.Storage.ClearAsync();
                await session.App.OpenAsync();
                Assert.Equal("third", await CopyAsync(session, "third"));
            }
        );

    [Fact]
    public Task Grants_every_permission_the_browser_grants_for_all_the_clipboard_among_them() =>
        WithBrowserAsync(
            null,
            async session => Assert.Equal("everything", await CopyAsync(session, "everything")),
            allPermissions: true
        );

    // Partial: upstream also refuses the newer names over CDP and checks local-network-access is still granted. Playwright makes the
    // grant here, so there is no CDP send to refuse.
    [Fact]
    public Task Partial_Grants_local_network_access_under_every_Chromium_name_for_it_and_the_one_name_an_older_Chromium_knows() =>
        WithBrowserAsync(
            new Dictionary<string, AppPermissionState> { ["local-network-access"] = AppPermissionState.Grant },
            async session =>
            {
                await session.Screen.NavigateAsync("/");
                Assert.Equal(
                    ["granted", "granted", "granted"],
                    (
                        await session
                            .Web()
                            .EvaluateAsync<string[]>(
                                "() => Promise.all(['local-network-access', 'local-network', 'loopback-network'].map((name) => navigator.permissions.query({ name }).then((status) => status.state, () => 'unknown')))"
                            )
                    )!
                );
            }
        );

    [Fact]
    public Task Leaves_the_clipboard_refused_when_the_target_grants_nothing() =>
        WithBrowserAsync(null, async session => Assert.Matches("NotAllowedError", await CopyAsync(session, "denied")));

    [Fact]
    public async Task Starts_an_attempt_under_all_on_a_browser_that_refuses_one_name_as_unknown_granting_the_rest()
    {
        using var site = await TinySite.StartAsync("<!doctype html><title>Permissions</title>");
        var projectRoot = Directory.CreateTempSubdirectory("e2e-permissions-").FullName;
        try
        {
            // Every context of every attempt from here on answers like an older Chrome over CDP that does not know localNetworkAccess.
            var spying = false;
            var calls = new List<bool>();
            var engine = EngineDefinitions.Of(
                WebDefinition.DefineWebEngine(
                    new WebEngineOptions { Headless = true },
                    settings => new WebEngineAdapter(settings)
                    {
                        GrantContextPermissions = (context, names) =>
                        {
                            if (spying)
                            {
                                lock (calls)
                                {
                                    calls.Add(names.Contains("local-network-access"));
                                }

                                if (names.Contains("local-network-access"))
                                {
                                    throw new PlaywrightException(
                                        "browserContext.grantPermissions: Unknown permission type: localNetworkAccess"
                                    );
                                }
                            }

                            return context.GrantPermissionsAsync(names);
                        },
                    }
                )
            );

            async Task<E2ESession> StartAsync() =>
                await E2ESession.StartAsync(
                    new E2ESessionOptions
                    {
                        Definition = engine,
                        BaseUrl = site.Url,
                        HookApp = HookApps.At(site.Url) with { AllPermissions = true },
                        TargetName = "web",
                        ProjectRoot = projectRoot,
                        TestTitle = "app permissions",
                        ActionTimeout = TimeSpan.FromSeconds(10),
                        TestTimeout = TimeSpan.FromSeconds(60),
                    }
                );

            var first = await StartAsync();
            await WebEngineTests.RunAsync(first, () => Task.CompletedTask);

            spying = true;
            var second = await StartAsync();
            await WebEngineTests.RunAsync(second, async () =>
            {
                // Refused with the whole list, then granted without the unknown name.
                Assert.Equal([true, false], calls);
                Assert.Equal("the rest", await CopyAsync(second, "the rest"));
            });
        }
        finally
        {
            Directory.Delete(projectRoot, recursive: true);
        }
    }

    /// <summary>Opens the app and copies <paramref name="text"/> through the async clipboard, reading it back: the text, or the error the page got.</summary>
    private static async Task<string> CopyAsync(E2ESession session, string text)
    {
        await session.Screen.NavigateAsync("/");
        return (
            await session
                .Web()
                .EvaluateAsync<string>(
                    "async (value) => { try { await navigator.clipboard.writeText(value); return await navigator.clipboard.readText(); } catch (error) { return String(error); } }",
                    text
                )
        )!;
    }

    /// <summary>Boots one engine into a running attempt for a target granting <paramref name="permissions"/>.</summary>
    private static async Task WithBrowserAsync(
        IReadOnlyDictionary<string, AppPermissionState>? permissions,
        Func<E2ESession, Task> body,
        bool allPermissions = false
    )
    {
        using var site = await TinySite.StartAsync("<!doctype html><title>Permissions</title>");
        var projectRoot = Directory.CreateTempSubdirectory("e2e-permissions-").FullName;
        try
        {
            var session = await E2ESession.StartAsync(
                new E2ESessionOptions
                {
                    Definition = EngineDefinitions.Of(WebEngine.Create(new WebEngineOptions { Headless = true })),
                    BaseUrl = site.Url,
                    HookApp = HookApps.At(site.Url) with { Permissions = permissions, AllPermissions = allPermissions },
                    TargetName = "web",
                    ProjectRoot = projectRoot,
                    TestTitle = "app permissions",
                    ActionTimeout = TimeSpan.FromSeconds(10),
                    TestTimeout = TimeSpan.FromSeconds(60),
                }
            );
            await WebEngineTests.RunAsync(session, () => body(session));
        }
        finally
        {
            Directory.Delete(projectRoot, recursive: true);
        }
    }
}

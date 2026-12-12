// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.Core;
using E2E.Tests.ToolLoopToolChoice;

namespace E2E.Tests.AgentNavigateVerb;

/// <summary>
/// Upstream's <c>describe('agent navigate tool')</c> of <c>tests/unit/agent-navigate-verb.test.ts</c>: the agent's <c>navigate</c> tool runs on browser
/// targets (<c>app.url</c>) and device targets. Core hands the URL to the engine's navigate as written; the engine resolves it and enforces its scheme policy.
/// Upstream's <c>runNavigate</c> is <see cref="RunNavigateAsync"/>: a fake engine whose navigate records the URL it opens, a scripted model that calls
/// <c>navigate</c> once, and the step's engine event. A device target opens a link where a browser target opens a URL, so a device's recorded URL is the
/// fake's opened link.
/// </summary>
public sealed class AgentNavigateToolTests
{
    private sealed record Navigated(
        IReadOnlyList<string> ToolNames,
        IReadOnlyList<string> Opened,
        string ToolResult,
        StepEvent? Action
    );

    /// <summary>A browser engine's rule, as the web engine applies it: <c>ResolveNavigationUrl</c> against the app's URL.</summary>
    private static Func<string, string> BrowserResolver(string? appUrl)
    {
        var baseUrl = appUrl is null ? null : E2E.Internal.Urls.NormalizeBaseUrl(appUrl);
        return url => E2E.Internal.Urls.ResolveNavigationUrl(url, baseUrl);
    }

    private static async Task<Navigated> RunNavigateAsync(
        string? appUrl = null,
        string? bundleId = null,
        string? linkBase = null,
        bool pinned = false,
        string? navigateUrl = null,
        Func<string, string>? resolve = null
    )
    {
        var navigated = new List<string>();
        var fake = new CoreFakeEngine(device: pinned, links: pinned)
        {
            OnNavigate = url =>
            {
                try
                {
                    navigated.Add(resolve is null ? url : resolve(url));
                    return null;
                }
                catch (TestException refusal)
                {
                    return refusal;
                }
            },
        };
        var turn = 0;
        var loop = new FakeLoopModel(_ =>
        {
            turn++;
            return turn == 1 && navigateUrl is not null
                ? ModelResponses.Call("navigate", new { url = navigateUrl })
                : ModelResponses.Done("passed", "done");
        });
        await using var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                EngineHandle = EngineHandleAdapter.ToHandle(fake),
                Model = loop.Model,
                BaseUrl = appUrl,
                BundleId = bundleId,
                LinkBase = linkBase,
                CacheEnabled = false,
                TestTitle = "navigate",
                AssertionTimeout = TimeSpan.FromSeconds(2),
                ActionTimeout = TimeSpan.FromSeconds(2),
                StepTimeout = TimeSpan.FromSeconds(5),
                TestTimeout = TimeSpan.FromSeconds(10),
            }
        );
        await session.Context.Agent.ActAsync("open the screen");
        var action = session
            .StepRecords.SelectMany(step => step.Events)
            .FirstOrDefault(entry => entry.Kind == StepEventKind.Engine);
        session.Complete();
        return new Navigated(
            loop.Calls[0].ToolNames,
            pinned ? [.. fake.OpenedLinks] : navigated,
            loop.Calls.Count > 1 ? loop.Calls[1].LastToolResult ?? "" : "",
            action
        );
    }

    [Fact]
    public async Task Is_offered_on_both_browser_targets_and_device_targets_that_declare_navigate()
    {
        Assert.Contains("navigate", (await RunNavigateAsync(appUrl: "http://127.0.0.1:9")).ToolNames);
        Assert.Contains("navigate", (await RunNavigateAsync(pinned: true, bundleId: "com.example.app")).ToolNames);
        Assert.Contains(
            "navigate",
            (await RunNavigateAsync(pinned: true, bundleId: "com.example.app", linkBase: "myapp://")).ToolNames
        );
    }

    [Fact]
    public async Task Hands_a_device_engine_the_URL_as_written_trimmed_and_records_it_as_given()
    {
        var relative = await RunNavigateAsync(
            pinned: true,
            bundleId: "com.example.app",
            linkBase: "myapp://",
            navigateUrl: " /orders/42 "
        );
        Assert.Equal(["/orders/42"], relative.Opened);
        Assert.Equal(StepEventKind.Engine, relative.Action?.Kind);
        Assert.Equal("navigate to \"/orders/42\"", relative.Action?.Detail);

        var absolute = await RunNavigateAsync(
            pinned: true,
            bundleId: "com.example.app",
            linkBase: "myapp://",
            navigateUrl: "myapp://orders/42?tab=items"
        );
        Assert.Equal(["myapp://orders/42?tab=items"], absolute.Opened);
        Assert.Equal("navigate to \"myapp://orders/42?tab=items\"", absolute.Action?.Detail);
    }

    [Fact]
    public async Task Records_a_browser_URL_on_the_apps_origin_without_that_origin_so_replay_opens_it_wherever_the_app_runs()
    {
        const string appUrl = "http://127.0.0.1:9/app/";
        var sameOrigin = await RunNavigateAsync(
            appUrl: appUrl,
            resolve: BrowserResolver(appUrl),
            navigateUrl: "http://127.0.0.1:9/app/orders"
        );
        Assert.Equal(["http://127.0.0.1:9/app/orders"], sameOrigin.Opened);
        Assert.Equal("navigate to \"/app/orders\"", sameOrigin.Action?.Detail);

        var relative = await RunNavigateAsync(appUrl: appUrl, resolve: BrowserResolver(appUrl), navigateUrl: "orders");
        Assert.Equal(["http://127.0.0.1:9/app/orders"], relative.Opened);
        Assert.Equal("navigate to \"orders\"", relative.Action?.Detail);
    }

    [Fact]
    public async Task Reports_the_engines_refusal_to_the_model_as_a_failed_navigate()
    {
        const string appUrl = "http://127.0.0.1:9";
        foreach (
            var bad in new[]
            {
                "file:///etc/passwd",
                "javascript:alert(1)",
                "data:text/html,x",
                "view-source:file:///etc/passwd",
                "myapp://orders/42",
            }
        )
        {
            var denied = await RunNavigateAsync(appUrl: appUrl, resolve: BrowserResolver(appUrl), navigateUrl: bad);
            Assert.Empty(denied.Opened);
            Assert.Contains("POLICY_DENIED", denied.ToolResult, StringComparison.Ordinal);
            Assert.Equal(StepEventKind.Engine, denied.Action?.Kind);
            Assert.Equal(StepEventStatus.Failed, denied.Action?.Status);
            Assert.Equal("POLICY_DENIED", denied.Action?.Code);
        }

        var noAppUrl = await RunNavigateAsync(resolve: BrowserResolver(null), navigateUrl: "/orders/42");
        Assert.Empty(noAppUrl.Opened);
        Assert.Contains("needs an app URL", noAppUrl.ToolResult, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Refuses_a_URL_with_credentials_before_the_engine_so_they_never_reach_the_step_log_or_the_cache()
    {
        foreach (var linkBase in new string?[] { "https://shop.example.com", null })
        {
            var device = await RunNavigateAsync(
                pinned: true,
                bundleId: "com.example.app",
                linkBase: linkBase,
                navigateUrl: "https://user:hunter22@shop.example.com/a"
            );
            Assert.Empty(device.Opened);
            Assert.Contains("POLICY_DENIED", device.ToolResult, StringComparison.Ordinal);
            Assert.DoesNotContain("hunter22", device.Action?.Detail ?? "", StringComparison.Ordinal);
        }

        var web = await RunNavigateAsync(
            appUrl: "http://127.0.0.1:9",
            navigateUrl: "http://user:hunter22@127.0.0.1:9/a"
        );
        Assert.Empty(web.Opened);
        Assert.Contains("POLICY_DENIED", web.ToolResult, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Refuses_scheme_relative_credentials_too_whatever_base_the_app_has()
    {
        const string appUrl = "http://127.0.0.1:9/app/";
        var runs = new[]
        {
            await RunNavigateAsync(
                appUrl: appUrl,
                resolve: BrowserResolver(appUrl),
                navigateUrl: " //user:hunter22@shop.example.com/a "
            ),
            await RunNavigateAsync(resolve: BrowserResolver(null), navigateUrl: " //user:hunter22@shop.example.com/a "),
            await RunNavigateAsync(
                pinned: true,
                bundleId: "com.example.app",
                linkBase: "https://shop.example.com",
                navigateUrl: " //user:hunter22@shop.example.com/a "
            ),
        };
        foreach (var denied in runs)
        {
            Assert.Empty(denied.Opened);
            Assert.Contains("POLICY_DENIED", denied.ToolResult, StringComparison.Ordinal);
            Assert.DoesNotContain("hunter22", denied.Action?.Detail ?? "", StringComparison.Ordinal);
        }
    }
}

// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Tests.AgentAct;
using E2E.Tests.Core;

namespace E2E.Tests.AgentScrollSettle;

/// <summary>
/// The look after scrolling to text. Upstream's fake engine shows nothing of a scroll until the late change, but a browser
/// shows the scroll at once, so the testbed page keeps changing until the late change lands. The browser test therefore
/// checks only part of upstream's "still waits for the final scrollIntoView operation to change the screen": a single late
/// change after a scroll cannot be shown, because the settle shape includes the scroll position, so it carries a name of
/// its own. "keeps the stability check without another change wait after %i pages" records the check upstream's executor
/// declares and replays on it.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class TheLookAfterScrollingToTextTests
{
    private const string Page = """
        <!doctype html>
        <html>
        <body>
          <p role="status">waiting</p>
          <p id="progress">idle</p>
          <div style="height:3000px"></div>
          <button id="row">Final row</button>
          <script>
            const result = document.querySelector('[role="status"]');
            const progress = document.getElementById('progress');
            const row = document.getElementById('row');
            const observer = new IntersectionObserver((entries) => {
              if (!entries[0].isIntersecting) return;
              observer.disconnect();
              // The operation keeps changing the screen while it runs: a real scroll shows at once, so a screen that
              // only changed once would look held still before the late change lands.
              let step = 0;
              const ticker = setInterval(() => { progress.textContent = 'loading ' + (++step); }, 20);
              setTimeout(() => {
                clearInterval(ticker);
                progress.textContent = 'loaded';
                result.textContent = 'in view';
              }, 250);
            });
            observer.observe(row);
            row.addEventListener('click', () => { result.textContent = 'tapped'; });
          </script>
        </body>
        </html>
        """;

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public async Task Keeps_the_stability_check_without_another_change_wait_after_N_pages(int pages)
    {
        var observations = 0;
        var afterScroll = 0;
        var executorCalls = 0;
        int? observationsAtLastSwipe = null;
        var beforeTap = new List<int>();
        var continuations = new List<bool>();
        var swipes = 0;
        var result = "waiting";

        Observation Scene()
        {
            var nodes = new List<SemanticNode>
            {
                new(new NodeRef("result", ""), Role: "status", Name: "Result", Text: result),
            };
            if (swipes >= 2)
            {
                nodes.Add(new SemanticNode(new NodeRef("one", ""), Role: "listitem", Text: "First row"));
                nodes.Add(new SemanticNode(new NodeRef("two", ""), Role: "listitem", Text: "Second row"));
            }

            if (swipes >= pages)
            {
                nodes.Add(
                    new SemanticNode(
                        new NodeRef("row", ""),
                        Role: "button",
                        Name: "Final row",
                        Rect: new BoundingBox(0, 20, 100, 40)
                    )
                );
            }

            return new Observation
            {
                Route = "/",
                Roots = [new SemanticNode(new NodeRef("root", ""), Role: "root", Children: nodes)],
                Viewport = new TraceViewport(390, 844),
            };
        }

        var engine = EngineManifest.DefineEngine(
            new EngineSpec
            {
                AppIdentity = (_, _) => "test-app",
                Name = "fake",
                Version = "1",
                Platform = "ios",
                Observe = (context, options) =>
                {
                    observations++;
                    return Task.FromResult(EngineHandleWrap.SnapshotOf(Scene()));
                },
                Locate = (expression, context) =>
                    Task.FromResult(LocatorResolver.Resolve(Scene(), expression, expression.IncludeHidden)),
                Perform = (nodeRef, action, context) =>
                {
                    if (action is LocatorAction.Swipe swipe)
                    {
                        swipes++;
                        observationsAtLastSwipe = observations;
                        continuations.Add(swipe.Continuation);
                    }

                    if (action is LocatorAction.Tap)
                    {
                        if (observationsAtLastSwipe is { } at)
                        {
                            beforeTap.Add(observations - at);
                        }

                        result = "tapped";
                    }

                    return Task.CompletedTask;
                },
                Actions = ["tap", "swipe"],
                Session = new EngineSessionSpec
                {
                    Open = (url, context) =>
                    {
                        swipes = 0;
                        result = "waiting";
                        return Task.CompletedTask;
                    },
                    Back = context => Task.CompletedTask,
                    Restart = context => Task.CompletedTask,
                    Reset = context => Task.CompletedTask,
                },
            }
        );
        var executor = new TestExecutor("scroll-settle", async (context, cancellationToken) =>
        {
            executorCalls++;
            await context.ObserveAsync(cancellationToken: cancellationToken);
            await context.Actions.ScrollUntilAsync("Final row", ScrollDirection.Down, null, cancellationToken);
            var started = observations;
            var screen = await context.ObserveAsync(cancellationToken: cancellationToken);
            afterScroll = observations - started;
            await context.Actions.TapAsync(
                ExecutorKit.TargetFor(screen.Text, "button \"Final row\""),
                cancellationToken
            );
            return ExecutorKit.Passed(
                "tapped the final row",
                new ReplayCheck
                {
                    Role = "status",
                    Name = "Result",
                    Check = "exact",
                    Expected = "tapped",
                }
            );
        }) { Version = "1" };
        var directory = Directory.CreateTempSubdirectory("e2e-scroll-settle-").FullName;
        try
        {
            await using var host = await Launch.LaunchAsync(
                engine,
                new LaunchOptions
                {
                    App = new LaunchApp { Url = "http://127.0.0.1:4500" },
                    Cwd = directory,
                    Env = new Dictionary<string, string?>(),
                    Agents = new Dictionary<string, AgentOptions>
                    {
                        ["default"] = new AgentOptions { Executor = executor },
                    },
                    Cache = new CacheConfig
                    {
                        Mode = CacheMode.ReadWrite,
                        Directory = Path.Combine(directory, "cache"),
                    },
                }
            );

            async Task<ActResult> RunAsync()
            {
                await using var session = await host.CreateAsync(
                    new ContextOptions { Name = "reaches-and-taps-the-row" }
                );
                await session.Screen.NavigateAsync("/");
                var acted = await session.Agent.ActAsync("reach and tap the final row");
                await Expect.That(session.Screen.GetByRole("status", "Result")).ToHaveTextAsync("tapped");
                return acted;
            }

            await RunAsync();
            Assert.DoesNotContain(true, continuations);
            continuations.Clear();
            var replayed = await RunAsync();

            Assert.Equal(1, executorCalls);
            Assert.Equal(("self-finalized", 2), (replayed.Cache?.Mode, replayed.Cache?.ReplayedActions));
            Assert.Equal(2, afterScroll);
            Assert.Equal(pages > 0 ? [4, 4] : [], beforeTap);
            Assert.Equal(pages > 0 ? [false, false, true] : [], continuations);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Waits_for_a_screen_the_final_scroll_into_view_operation_keeps_changing_to_hold_still()
    {
        using var site = await TinySite.StartAsync(context => TinySite.RespondAsync(context, Page));
        string? afterScroll = null;
        var calls = 0;
        var model = new ScriptedModel(request =>
        {
            var prompt = string.Join('\n', request.Messages.Select(message => message.Content));
            switch (calls++)
            {
                case 0:
                    return ModelResponses.Call("scroll_to", new { text = "Final row" });
                case 1:
                    afterScroll = request.Messages.Last(message => message.Role == "tool").Content;
                    var reference = Regex.Match(afterScroll!, @"#(e\d+) button ""Final row""").Groups[1].Value;
                    return ModelResponses.Call("tap", new { target = reference });
                default:
                    return ModelResponses.Done("passed", "tapped the final row");
            }
        });
        await using var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(new WebEngineAdapter(headless: true)),
                Model = model,
                BaseUrl = site.Url,
                CacheEnabled = false,
                TestTitle = "reaches and taps the row",
                AssertionTimeout = TimeSpan.FromSeconds(5),
                ActionTimeout = TimeSpan.FromSeconds(10),
                StepTimeout = TimeSpan.FromSeconds(20),
                TestTimeout = TimeSpan.FromSeconds(30),
            }
        );
        Exception? error = null;
        try
        {
            await session.Context.Screen.NavigateAsync("/");
            await session.Context.Agent.ActAsync("reach and tap the final row");
            await Expect.That(session.Context.Screen.GetByRole("status")).ToHaveTextAsync("tapped");
        }
        catch (Exception ex)
        {
            error = ex;
        }

        session.Complete(error);
        Assert.Null(error);
        Assert.Contains("in view", afterScroll, StringComparison.Ordinal);
    }
}

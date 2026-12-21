// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.UploadActions;
using static E2E.Tests.CheckActions.CheckPage;

namespace E2E.Tests.Actions;

/// <summary>
/// Partial ports of upstream "dispatches %j to locator.%s" (clear, selectOption by label, value and index) and the node swipe: the upstream tests check call arguments and a wheel on stubs. The port checks the
/// effect on a live page, since the page calls are made inside the engine. <c>longPress</c>, <c>dragTo</c>, and the node swipe's missing-box case are not ported: the port has no long press,
/// no <c>dragTo</c>, and scrolls a node with <c>scrollBy</c>, which needs no box (COMPATIBILITY.md).
/// The five upload <c>it</c>s (upstream #958) run on a live page as well: the first two are <c>Partial_</c>, since they check the
/// order and the arguments of stubbed page calls, and the others check the same outcome the stubs do.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class DispatchLocatorActionTests
{
    [Theory]
    [InlineData("clear")]
    [InlineData("selectOption label")]
    [InlineData("selectOption value")]
    [InlineData("selectOption index")]
    public async Task Changes_the_field_or_the_selected_option_as_the_action_says(string action)
    {
        await RunAsync(
            """
            <input aria-label="Note" value="draft">
            <select aria-label="Color"><option>Red</option><option>Blue</option></select>
            """,
            async session =>
            {
                if (action == "clear")
                {
                    await session.PerformAsync(
                        await FindByNameAsync(session, "Note"),
                        new LocatorAction.Clear(),
                        CancellationToken.None
                    );
                    Assert.Equal(
                        "",
                        await EvaluateAsync<string>(session, "() => document.querySelector('input').value")
                    );
                }
                else
                {
                    var option = action switch
                    {
                        "selectOption value" => new LocatorAction.Select(new SelectOption { Value = "Blue" }),
                        "selectOption index" => new LocatorAction.Select(new SelectOption { Index = 1 }),
                        _ => new LocatorAction.Select("Blue"),
                    };
                    await session.PerformAsync(await FindByNameAsync(session, "Color"), option, CancellationToken.None);
                    Assert.Equal(
                        "Blue",
                        await EvaluateAsync<string>(session, "() => document.querySelector('select').value")
                    );
                }
            }
        );
    }

    [Fact]
    public async Task Scrolls_a_node_with_a_wheel_gesture_sized_by_its_own_box()
    {
        await RunAsync(
            """
            <div role="region" aria-label="Box" tabindex="0" style="width:400px;height:300px;overflow:auto">
              <div style="width:2000px;height:2000px"></div>
            </div>
            """,
            async session =>
            {
                var box = await FindByNameAsync(session, "Box");
                async Task<string> OffsetAsync() =>
                    await EvaluateAsync<string>(
                        session,
                        "() => document.querySelector('div').scrollLeft + ',' + document.querySelector('div').scrollTop"
                    );

                await session.PerformAsync(
                    box,
                    new LocatorAction.Swipe(ScrollDirection.Down, 0.5, TimeSpan.FromMilliseconds(400)),
                    CancellationToken.None
                );
                Assert.Equal("0,150", await OffsetAsync());

                await session.PerformAsync(
                    box,
                    new LocatorAction.Swipe(ScrollDirection.Right, 0.5, TimeSpan.FromMilliseconds(400)),
                    CancellationToken.None
                );
                Assert.Equal("200,150", await OffsetAsync());

                await session.PerformAsync(
                    box,
                    new LocatorAction.Swipe(ScrollDirection.Left, 0.8, TimeSpan.FromMilliseconds(150)),
                    CancellationToken.None
                );
                Assert.Equal("0,150", await OffsetAsync());
            }
        );
    }

    [Fact]
    public async Task Partial_Uploads_through_a_file_chooser_it_awaits_before_clicking_a_button()
    {
        // Partial: upstream stubs the page and checks the order of the chooser wait, the click, and the file set, and that the element's
        // own setInputFiles is never called. The port cannot see calls inside the engine: the button's click opens the chooser at once,
        // so the chooser must have been awaited first for the files to land, and the button is clicked once.
        await RunAsync(
            $"""
            <button type="button" onclick="document.getElementById('avatar').click()">Choose avatar</button>
            <input id="avatar" type="file" hidden>{CountClicks}
            """,
            async session =>
            {
                await session.PerformAsync(
                    await FindByNameAsync(session, "Choose avatar"),
                    new LocatorAction.SetInputFiles([UploadPage.AvatarFile]),
                    CancellationToken.None
                );
                Assert.Equal(
                    "avatar.png",
                    await EvaluateAsync<string>(session, "() => document.getElementById('avatar').files[0].name")
                );
                Assert.Equal(2, await EvaluateAsync<int>(session, "() => window.clicks"));
            }
        );
    }

    [Fact]
    public async Task Partial_Sets_a_file_input_directly()
    {
        // Partial: upstream checks the element's setInputFiles call and that no click or chooser wait happened. The port checks the page saw no click.
        await RunAsync($"""<input id="avatar" type="file" aria-label="Avatar">{CountClicks}""", async session =>
        {
            await session.PerformAsync(
                await FindByNameAsync(session, "Avatar"),
                new LocatorAction.SetInputFiles([UploadPage.AvatarFile]),
                CancellationToken.None
            );
            Assert.Equal(
                "avatar.png",
                await EvaluateAsync<string>(session, "() => document.getElementById('avatar').files[0].name")
            );
            Assert.Equal(0, await EvaluateAsync<int>(session, "() => window.clicks"));
        });
    }

    [Fact]
    public async Task Fails_as_NOT_ACTIONABLE_when_the_click_opens_no_file_chooser()
    {
        await RunAsync(
            """<button type="button">Choose avatar</button>""",
            async session =>
            {
                var pick = await FindByNameAsync(session, "Choose avatar");
                var error = await Assert.ThrowsAsync<EngineException>(() =>
                    session.PerformAsync(
                        pick,
                        new LocatorAction.SetInputFiles([UploadPage.AvatarFile]),
                        CancellationToken.None
                    )
                );
                Assert.Equal("NOT_ACTIONABLE", error.Code);
                Assert.Contains("opened no file chooser", error.Message, StringComparison.Ordinal);
            },
            // The click must finish inside the budget for the chooser wait to be what runs out; on a loaded runner a 2 s budget can end in the click.
            actionTimeout: TimeSpan.FromSeconds(6)
        );
    }

    [Fact]
    public async Task Sets_no_files_when_the_operation_is_cancelled_while_the_chooser_is_pending()
    {
        // The chooser opens 1.2 s after the click, well after the cancel and inside the action budget.
        await RunAsync(
            """
            <button type="button" onclick="setTimeout(() => document.getElementById('avatar').click(), 1200)">Choose avatar</button>
            <input id="avatar" type="file" hidden>
            """,
            async session =>
            {
                var pick = await FindByNameAsync(session, "Choose avatar");
                using var cancel = new CancellationTokenSource();
                var upload = session.PerformAsync(
                    pick,
                    new LocatorAction.SetInputFiles([UploadPage.AvatarFile]),
                    cancel.Token
                );
                await Task.Delay(TimeSpan.FromMilliseconds(300));
                await cancel.CancelAsync();
                Assert.Equal("CANCELLED", (await Assert.ThrowsAsync<EngineException>(() => upload)).Code);

                await Task.Delay(TimeSpan.FromMilliseconds(1500));
                Assert.Equal(
                    0,
                    await EvaluateAsync<int>(session, "() => document.getElementById('avatar').files.length")
                );
            }
        );
    }

    [Fact]
    public async Task Reports_a_failed_click_without_leaving_the_chooser_wait_unhandled()
    {
        // A disabled button never becomes clickable, so the click fails while the chooser wait is still pending.
        var unobserved = new List<string>();
        void OnUnobserved(object? sender, UnobservedTaskExceptionEventArgs args)
        {
            lock (unobserved)
            {
                // Only this test's own wait ends by its timeout. An earlier upload test's wait left pending ends with its closed page
                // instead (a target-closed error), so a timeout that names the chooser is the one this test must not leave unobserved.
                if (
                    args
                        .Exception.Flatten()
                        .InnerExceptions.Any(error =>
                            error is Microsoft.Playwright.PlaywrightException
                            && error.Message.Contains("Timeout", StringComparison.Ordinal)
                        )
                )
                {
                    unobserved.Add(args.Exception.ToString());
                }
            }
        }

        // The listener is process-wide: finalize what earlier tests left behind before it starts, so only this test's tasks reach it.
        for (var round = 0; round < 2; round++)
        {
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true);
            GC.WaitForPendingFinalizers();
        }

        TaskScheduler.UnobservedTaskException += OnUnobserved;
        try
        {
            await RunAsync("""<button type="button" disabled>Choose avatar</button>""", async session =>
            {
                var pick = await FindByNameAsync(session, "Choose avatar");
                var error = await Assert.ThrowsAsync<EngineException>(() =>
                    session.PerformAsync(
                        pick,
                        new LocatorAction.SetInputFiles([UploadPage.AvatarFile]),
                        CancellationToken.None
                    )
                );
                Assert.Equal("NOT_ACTIONABLE", error.Code);

                // Let the chooser wait fail on its own timeout, then collect it: an unobserved fault surfaces from the finalizer.
                await Task.Delay(TimeSpan.FromSeconds(1));
            });
            for (var round = 0; round < 3; round++)
            {
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true);
                GC.WaitForPendingFinalizers();
                await Task.Delay(100);
            }
        }
        finally
        {
            TaskScheduler.UnobservedTaskException -= OnUnobserved;
        }

        List<string> leaked;
        lock (unobserved)
        {
            leaked = unobserved
                .Where(text => text.Contains("filechooser", StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        Assert.True(
            leaked.Count == 0,
            "An unobserved task exception names the file chooser:\n" + string.Join("\n---\n", leaked)
        );
    }

    private static async Task<SemanticNode> FindByNameAsync(IEngineSession session, string name)
    {
        var observation = await session.ObserveAsync(CancellationToken.None);
        return Flatten(observation.Roots).First(node => node.Name == name);
    }
}

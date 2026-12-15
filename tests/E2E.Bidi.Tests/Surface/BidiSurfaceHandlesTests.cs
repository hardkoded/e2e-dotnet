// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;
using BrowserName = E2E.Bidi.Install.BrowserName;
using Fake = E2E.Bidi.Tests.FakeBrowserSession;

namespace E2E.Bidi.Tests.Surface;

/// <summary>
/// Ported from <c>describe('BidiSurface handles')</c> in upstream's <c>packages/bidi/tests/unit/surface.test.ts</c>. Not ported:
/// <c>opens a plain handle</c> (it reads the JavaScript prototype of the handle object, <c>Object.getPrototypeOf(handle)</c>, which has no
/// C# form: the port's hooks are the members of <see cref="BidiHandle"/>), and the <c>expect(context)</c> half of <c>adds the browser members to
/// context flat</c> (the deprecated <c>browser</c> alias is not ported).
/// </summary>
public sealed class BidiSurfaceHandlesTests
{
    private static async Task<EngineException> Rejects(Func<Task> run, string code)
    {
        var failure = await Assert.ThrowsAsync<EngineException>(run);
        Assert.Equal(code, failure.Code);
        return failure;
    }

    [Fact]
    public async Task Changes_nothing_once_its_handle_closed_under_a_new_tab_a_restart_or_a_clear()
    {
        var fake = await Fake.StartAsync();
        var worker = await fake.StartedWorkerAsync();

        // The handle closes right after `newTab` made its last check, before its caller resumes: nothing is shown.
        foreach (
            var run in new Func<BidiSurface, Task>[]
            {
                surface => surface.OpenTabAsync(Fake.Operation()),
                surface => surface.RestartAsync(Fake.Operation()),
            }
        )
        {
            var surface = await worker.OpenSurfaceAsync(Fake.Listening());
            Task? ending = null;
            surface.AfterNewTabForTest = _ => ending = surface.DisposeAsync(Fake.Cleanup);
            await Rejects(() => run(surface), "INVALID_STATE");
            await ending!;
            Assert.Null(surface.ShownTab());
            var none = Assert.Throws<EngineException>(() => surface.TabFor(OperationContext.Test));
            Assert.Contains("no app page is open", none.Message, StringComparison.Ordinal);
        }

        // A clear that outlived its budget: the user context it got after its handle closed is removed, and the next handle's stands.
        var cleared = await worker.OpenSurfaceAsync(Fake.Listening());
        var created = new TaskCompletionSource<FakeAnswer>(TaskCreationOptions.RunContinuationsAsynchronously);
        fake.Stall("browser.createUserContext", created);
        await Rejects(() => cleared.ResetAsync(Fake.Operation(50)), "OPERATION_TIMEOUT");
        fake.Unanswer("browser.createUserContext");
        await cleared.DisposeAsync(Fake.Cleanup);
        var next = await worker.OpenSurfaceAsync(Fake.Listening());
        var shown = next.ShownTab()!.Context;
        created.SetResult(FakeAnswer.Success("""{"userContext":"late"}"""));
        await Fake.WaitForAsync(() =>
            fake.Calls("browser.removeUserContext").Any(each => UserContextOf(each) == "late")
        );
        Assert.DoesNotContain("late", fake.Calls("browsingContext.create").Select(UserContextOf));
        Assert.Equal([shown], next.OpenTabs().Select(tab => tab.Context));
    }

    private static string? UserContextOf(Sent sent) =>
        sent.Params.TryGetProperty("userContext", out var value) ? value.GetString() : null;

    [Fact]
    public async Task Partial_Opens_no_user_context_again_once_its_handle_closed()
    {
        var fake = await Fake.StartAsync();
        var worker = await fake.StartedWorkerAsync();
        var surface = await worker.OpenSurfaceAsync(Fake.Listening());
        await surface.DisposeAsync(Fake.Cleanup);
        var contexts = fake.Calls("browser.createUserContext").Count;
        await Rejects(() => surface.ResetAsync(Fake.Operation()), "INVALID_STATE");

        // The port's storage is bytes, so a restore has no Blob to read across the close: the closed handle refuses it all the same.
        var restoring = await worker.OpenSurfaceAsync(Fake.Listening());
        await restoring.DisposeAsync(Fake.Cleanup);

        // A well-formed snapshot, so what refuses it is the closed handle and not its bytes.
        var snapshot = System.Text.Encoding.UTF8.GetBytes(
            JsonSerializer.Serialize(
                new
                {
                    format = "e2e-bidi-storage",
                    version = 1,
                    data = new { cookies = Array.Empty<object>(), origins = Array.Empty<object>() },
                }
            )
        );
        await Rejects(
            () => restoring.SetStorageAsync(new EngineStorageData(snapshot), Fake.Operation()),
            "INVALID_STATE"
        );

        // The second handle's own user context, and none after either close.
        Assert.Equal(contexts + 1, fake.Calls("browser.createUserContext").Count);
    }

    [Fact]
    public async Task Opens_a_tab_in_front_only_once_the_gesture_under_way_on_Firefox_ended_so_the_new_tab_takes_none_of_its_input()
    {
        var fake = await Fake.StartAsync(BrowserName.Firefox);
        var worker = await fake.StartedWorkerAsync(new BidiOptions { Browser = BrowserName.Firefox });
        var first = await worker.OpenSurfaceAsync(Fake.Listening());
        var pressed = new TaskCompletionSource<FakeAnswer>(TaskCreationOptions.RunContinuationsAsynchronously);
        var before = fake.Calls("input.performActions").Count;
        fake.Stall("input.performActions", pressed);
        var gesture = first.PressKeyAsync("Enter", Fake.Operation());
        await Fake.WaitForAsync(() => fake.Calls("input.performActions").Count == before + 1);
        fake.Unanswer("input.performActions");
        var tabs = fake.Calls("browsingContext.create").Count;
        var opening = worker.OpenSurfaceAsync(Fake.Listening());
        await Fake.WaitForAsync(() => fake.Calls("browser.createUserContext").Count > 1);
        await Task.Delay(20);
        Assert.Equal(tabs, fake.Calls("browsingContext.create").Count);
        pressed.SetResult(FakeAnswer.Success("{}"));
        await gesture;
        await opening;
        Assert.Equal(tabs + 1, fake.Calls("browsingContext.create").Count);

        // The key went to the first handle's tab, the one in front while it was pressed.
        Assert.Equal(first.OpenTabs()[0].Context, fake.Landed[before]);
    }

    [Fact]
    public async Task Registers_preload_scripts_once_per_browser_session_rather_than_per_handle()
    {
        var fake = await Fake.StartAsync();
        var worker = await fake.StartedWorkerAsync();
        var preloadsAfterStart = fake.Calls("script.addPreloadScript");
        Assert.NotEmpty(preloadsAfterStart);
        foreach (var call in preloadsAfterStart)
        {
            Assert.False(call.Params.TryGetProperty("userContexts", out _));
        }

        var first = await worker.OpenSurfaceAsync(Fake.Listening());
        var second = await worker.OpenSurfaceAsync(Fake.Listening());
        await first.ResetAsync(Fake.Operation());
        Assert.Equal(preloadsAfterStart.Count, fake.Calls("script.addPreloadScript").Count);
        await first.DisposeAsync(Fake.Cleanup);
        await second.DisposeAsync(Fake.Cleanup);
    }

    [Fact]
    public async Task Closes_the_browser_if_startup_is_cancelled_while_preload_scripts_register()
    {
        var fake = await Fake.StartAsync();
        var stalled = new TaskCompletionSource<FakeAnswer>(TaskCreationOptions.RunContinuationsAsynchronously);
        fake.Stall("script.addPreloadScript", stalled);
        using var controller = new CancellationTokenSource();
        var starting = BidiWorker.StartAsync(Fake.Resolve(), Fake.StartOptions(false, controller.Token), (_, _) =>
            Task.FromResult(fake.Browser)
        );
        await Fake.WaitForAsync(() => fake.Calls("script.addPreloadScript").Count > 0);
        await controller.CancelAsync();
        await Rejects(() => starting, "CANCELLED");
        Assert.Equal(1, fake.Closed);
    }

    [Fact]
    public async Task Skips_pointer_reset_on_Chromium_and_resets_on_Firefox_only_after_a_pointer_move()
    {
        var chromiumFake = await Fake.StartAsync(BrowserName.Chromium);
        var chromiumWorker = await chromiumFake.StartedWorkerAsync(new BidiOptions { Browser = BrowserName.Chromium });
        var c1 = await chromiumWorker.OpenSurfaceAsync(Fake.Listening());
        await c1.OpenTabs()[0].Mouse.MoveAsync(50, 50);
        var c2 = await chromiumWorker.OpenSurfaceAsync(Fake.Listening());
        Assert.Single(chromiumFake.Calls("input.performActions"));
        await c1.DisposeAsync(Fake.Cleanup);
        await c2.DisposeAsync(Fake.Cleanup);

        var firefoxFake = await Fake.StartAsync(BrowserName.Firefox);
        var firefoxWorker = await firefoxFake.StartedWorkerAsync(new BidiOptions { Browser = BrowserName.Firefox });
        var f1 = await firefoxWorker.OpenSurfaceAsync(Fake.Listening());

        // First tab in a fresh Firefox window resets the pointer once.
        Assert.Single(firefoxFake.Calls("input.performActions"));

        // Next handle skips the reset because the pointer is still at (0, 0).
        var f2 = await firefoxWorker.OpenSurfaceAsync(Fake.Listening());
        Assert.Single(firefoxFake.Calls("input.performActions"));

        // Moving the pointer marks it dirty, so the next handle resets it again.
        await f2.OpenTabs()[0].Mouse.MoveAsync(80, 40);
        var f3 = await firefoxWorker.OpenSurfaceAsync(Fake.Listening());
        Assert.Equal(3, firefoxFake.Calls("input.performActions").Count);

        // Subsequent handle without another move skips the reset again.
        var f4 = await firefoxWorker.OpenSurfaceAsync(Fake.Listening());
        Assert.Equal(3, firefoxFake.Calls("input.performActions").Count);
        foreach (var handle in new[] { f1, f2, f3, f4 })
        {
            await handle.DisposeAsync(Fake.Cleanup);
        }
    }

    [Fact]
    public async Task Always_resets_the_window_pointer_on_headed_Firefox_because_physical_cursor_moves_bypass_Mouse()
    {
        var fake = await Fake.StartAsync(BrowserName.Firefox);
        var worker = await fake.StartedWorkerAsync(new BidiOptions { Browser = BrowserName.Firefox }, headed: true);
        var h1 = await worker.OpenSurfaceAsync(Fake.Listening());
        var h2 = await worker.OpenSurfaceAsync(Fake.Listening());
        Assert.Equal(2, fake.Calls("input.performActions").Count);
        await h1.DisposeAsync(Fake.Cleanup);
        await h2.DisposeAsync(Fake.Cleanup);
    }

    [Fact]
    public async Task Partial_Adds_the_browser_members_to_context_flat_and_names_the_browser_in_metadata()
    {
        var fake = await Fake.StartAsync();
        var surface = await fake.StartedAsync();
        var browser = new BidiBrowser(surface, new BidiSteps(() => null, TimeSpan.FromSeconds(30)), url => url);

        // Deprecated on arrival: screens replace them on `context`, so the port has no member of the name.
        foreach (
            var name in new[]
            {
                "Name",
                "Version",
                "Tabs",
                "NewTab",
                "WaitForPopup",
                "TabsAsync",
                "NewTabAsync",
                "WaitForPopupAsync",
            }
        )
        {
            Assert.Null(typeof(BidiBrowser).GetProperty(name));
            Assert.Null(typeof(BidiBrowser).GetMethod(name));
        }

        Assert.Equal(new BidiMetadata(BrowserName.Chromium, surface.Identity().Version), browser.Metadata);
        Assert.Equal(
            surface.Identity().Name,
            browser.Metadata.Browser == BrowserName.Chromium ? "chromium" : "firefox"
        );
        await surface.DisposeAsync(Fake.Cleanup);
    }

    [Fact]
    public async Task Syncs_a_painted_frame_in_an_isolated_sandbox_before_context_mouse_wheel_on_Firefox_only_and_caps_stalled_waits_below_the_budget()
    {
        static bool IsWheel(Sent call) =>
            call.Method == "input.performActions"
            && call.Params.GetProperty("actions")
                .EnumerateArray()
                .Any(action => action.GetProperty("type").GetString() == "wheel");

        static bool IsFrameSync(Sent call) =>
            call.Method == "script.callFunction"
            && call.Params.GetProperty("target").TryGetProperty("sandbox", out var sandbox)
            && sandbox.GetString() == "e2e-frame";

        var chromiumFake = await Fake.StartAsync(BrowserName.Chromium);
        var chromiumSurface = await chromiumFake.StartedAsync(new BidiOptions { Browser = BrowserName.Chromium });
        var chromium = new BidiBrowser(chromiumSurface, new BidiSteps(() => null, TimeSpan.FromSeconds(30)), url =>
            url
        );
        var beforeChromium = chromiumFake.AllSent.Count;
        await chromium.Mouse.WheelAsync(0, 240);
        var chromiumSent = chromiumFake.AllSent.Skip(beforeChromium).ToList();
        Assert.DoesNotContain(chromiumSent, call => call.Method == "script.callFunction");
        Assert.Contains(chromiumSent, IsWheel);
        await chromiumSurface.DisposeAsync(Fake.Cleanup);

        var firefoxFake = await Fake.StartAsync(BrowserName.Firefox);
        var firefoxSurface = await firefoxFake.StartedAsync(new BidiOptions { Browser = BrowserName.Firefox });
        var firefox = new BidiBrowser(firefoxSurface, new BidiSteps(() => null, TimeSpan.FromSeconds(30)), url => url);
        var beforeFirefox = firefoxFake.AllSent.Count;
        await firefox.Mouse.WheelAsync(0, 240);
        var firefoxSent = firefoxFake.AllSent.Skip(beforeFirefox).ToList();
        var frameIndex = firefoxSent.FindIndex(call => IsFrameSync(call));
        var wheelIndex = firefoxSent.FindIndex(call => IsWheel(call));
        Assert.True(frameIndex >= 0);
        Assert.True(wheelIndex > frameIndex);

        // A stalled frame sync (e.g. paused/frozen timers) must cap below the step budget so wheel still dispatches.
        var stalled = new TaskCompletionSource<FakeAnswer>(TaskCreationOptions.RunContinuationsAsynchronously);
        firefoxFake.Answers["script.callFunction"] = command =>
            command.GetProperty("target").TryGetProperty("sandbox", out var sandbox)
            && sandbox.GetString() == "e2e-frame"
                ? stalled.Task
                : Task.FromResult(FakeAnswer.Success("""{"type":"success","realm":"r","result":{"type":"null"}}"""));
        var shortFirefox = new BidiBrowser(
            firefoxSurface,
            new BidiSteps(() => null, TimeSpan.FromMilliseconds(600)),
            url => url
        );
        var beforeStalled = firefoxFake.AllSent.Count;
        await shortFirefox.Mouse.WheelAsync(0, 120);
        Assert.Contains(firefoxFake.AllSent.Skip(beforeStalled), IsWheel);
        stalled.SetResult(FakeAnswer.Success("""{"type":"success","realm":"r","result":{"type":"undefined"}}"""));
        firefoxFake.Unanswer("script.callFunction");
        await firefoxSurface.DisposeAsync(Fake.Cleanup);
    }

    [Fact]
    public async Task Forgets_the_tabs_it_opened_once_they_closed_or_the_handle_closed()
    {
        var fake = await Fake.StartAsync();
        var surface = await fake.StartedAsync();
        await surface.OpenTabAsync(Fake.Operation());
        fake.Emit("browsingContext.contextDestroyed", Fake.TopLevel("tab3", "uc1"));
        await Fake.WaitForAsync(() => surface.OwnContextsForTest.Count == 1);
        Assert.Equal(["tab2"], surface.OwnContextsForTest);
        await surface.DisposeAsync(Fake.Cleanup);
        Assert.Empty(surface.OwnContextsForTest);
    }

    [Fact]
    public async Task Asks_again_at_the_next_teardown_for_a_user_context_the_browser_did_not_remove()
    {
        var fake = await Fake.StartAsync();
        var worker = await fake.StartedWorkerAsync();
        fake.Answer("browser.removeUserContext", FakeAnswer.Error("unknown error"));
        await (await worker.OpenSurfaceAsync(Fake.Listening())).DisposeAsync(Fake.Cleanup);
        fake.Unanswer("browser.removeUserContext");
        await (await worker.OpenSurfaceAsync(Fake.Listening())).DisposeAsync(Fake.Cleanup);
        Assert.Equal(["uc1", "uc1", "uc3"], fake.Calls("browser.removeUserContext").Select(UserContextOf));
        await (await worker.OpenSurfaceAsync(Fake.Listening())).DisposeAsync(Fake.Cleanup);

        // Confirmed gone, it is not asked for again.
        Assert.Equal(["uc1", "uc1", "uc3", "uc5"], fake.Calls("browser.removeUserContext").Select(UserContextOf));
    }

    [Fact]
    public async Task Adopts_no_popup_that_closed_while_the_engine_opened_a_tab()
    {
        var fake = await Fake.StartAsync();
        var surface = await fake.StartedAsync();
        var created = new TaskCompletionSource<FakeAnswer>(TaskCreationOptions.RunContinuationsAsynchronously);
        fake.Stall("browsingContext.create", created);
        var opening = surface.OpenTabAsync(Fake.Operation());
        await Fake.WaitForAsync(() => fake.Calls("browsingContext.create").Count == 2);
        fake.Emit("browsingContext.contextCreated", Fake.TopLevel("popup", "uc1"));
        fake.Emit("browsingContext.contextDestroyed", Fake.TopLevel("popup", "uc1"));
        await Task.Delay(100);
        created.SetResult(FakeAnswer.Success("""{"context":"mine"}"""));
        await opening;
        Assert.Equal(["tab2", "mine"], surface.OpenTabs().Select(tab => tab.Context));
    }

    [Fact]
    public async Task Runs_two_handles_side_by_side_on_one_browser_each_with_its_own_user_context_tabs_and_events()
    {
        var fake = await Fake.StartAsync();
        var worker = await fake.StartedWorkerAsync();
        var heardFirst = new Heard();
        var heardSecond = new Heard();
        var first = await worker.OpenSurfaceAsync(Fake.Listening(heardFirst));
        var second = await worker.OpenSurfaceAsync(Fake.Listening(heardSecond));
        Assert.Equal(2, fake.Calls("browser.createUserContext").Count);
        Assert.Equal(["tab2"], first.OpenTabs().Select(tab => tab.Context));
        Assert.Equal(["tab4"], second.OpenTabs().Select(tab => tab.Context));

        // A popup goes to the handle whose user context it opened in, and nowhere else.
        fake.Emit("browsingContext.contextCreated", Fake.TopLevel("popup", "uc3", "http://app/help"));
        await Fake.WaitForAsync(() => second.OpenTabs().Count == 2);
        Assert.Equal(["tab2"], first.OpenTabs().Select(tab => tab.Context));
        Assert.Equal(["tab4", "popup"], second.OpenTabs().Select(tab => tab.Context));
        Assert.Contains(new EngineEvent.Navigation("the app opened a new tab at http://app/help"), heardSecond.Events);
        Assert.Empty(heardFirst.Events);

        // Console lines and page errors go to the handle whose tab logged them.
        fake.CreatedIn("session-tab2", 1, "tab2");
        fake.CreatedIn("session-popup", 1, "popup");
        fake.CreatedIn("session-tab4", 1, "tab4");
        fake.LogIn("session-tab2", 1, "warning", "careful");
        fake.ThrowIn("session-popup", 1, "TypeError: x is undefined\n    at http://app/help:1:1");
        await Fake.WaitForAsync(() => !heardFirst.Events.IsEmpty && heardSecond.Events.Count >= 2);
        Assert.Equal([new EngineEvent.Console(AppLogLevel.Warning, "careful")], heardFirst.Events);
        Assert.Contains(
            new EngineEvent.PageError("TypeError: x is undefined at http://app/help:1:1"),
            heardSecond.Events
        );

        // Closing one leaves the other running.
        await first.DisposeAsync(Fake.Cleanup);
        Assert.Equal(["uc1"], fake.Calls("browser.removeUserContext").Select(UserContextOf));
        Assert.Equal(["tab4", "popup"], second.OpenTabs().Select(tab => tab.Context));
        fake.LogIn("session-tab4", 1, "log", "still here");
        await Fake.WaitForAsync(() =>
            heardSecond.Events.Contains(new EngineEvent.Console(AppLogLevel.Info, "still here"))
        );
    }

    /// <summary>Waits for the line a test logs last, from a context that always reports, so what came before it has reached the handle.</summary>
    private static async Task<List<EngineEvent>> SettledAsync(Fake fake, Heard heard, string session, int id)
    {
        fake.LogIn(session, id, "log", "settled");
        var last = new EngineEvent.Console(AppLogLevel.Info, "settled");
        await Fake.WaitForAsync(() => heard.Events.Contains(last));
        return [.. heard.Events.Where(each => each != last)];
    }

    [Fact]
    public async Task Reports_what_a_frame_in_another_process_and_a_worker_logged_to_the_handle_whose_tab_holds_them_on_Chromium()
    {
        var fake = await Fake.StartAsync();
        var worker = await fake.StartedWorkerAsync();
        var heard = new Heard();
        await worker.OpenSurfaceAsync(Fake.Listening(heard));
        fake.Emit("browsingContext.contextCreated", FrameOf("frame", "uc1", "tab2"));
        fake.CreatedIn("session-tab2", 1, "tab2");
        fake.CreatedIn("session-frame", 1, "frame");
        fake.AttachedIn("session-tab2", "session-worker", "worker", "tab2");
        // A service worker is attached under the page it serves, and again under a session of no page.
        fake.AttachedIn("session-tab2", "session-service", "service_worker");
        fake.AttachedIn("session-elsewhere", "session-service-again", "service_worker");
        fake.LogIn("session-frame", 1, "error", "from the frame");
        fake.LogIn("session-worker", 1, "log", "from the worker");
        fake.ThrowIn("session-worker", 1, "Error: worker boom\n    at blob:1:1");
        fake.LogIn("session-service", 1, "log", "from the service worker");
        // web() reports no uncaught error of a service worker.
        fake.ThrowIn("session-service", 1, "Error: service boom\n    at sw:1:1");
        fake.LogIn("session-service-again", 1, "log", "from the same service worker");
        // A context the worker never saw created belongs to no frame.
        fake.LogIn("session-tab2", 7, "log", "from nowhere");
        Assert.Equal(
            [
                new EngineEvent.Console(AppLogLevel.Error, "from the frame"),
                new EngineEvent.Console(AppLogLevel.Info, "from the worker"),
                new EngineEvent.PageError("Error: worker boom at blob:1:1"),
                new EngineEvent.Console(AppLogLevel.Info, "from the service worker"),
            ],
            await SettledAsync(fake, heard, "session-tab2", 1)
        );
        var subscribed = fake.Calls("session.subscribe")
            .SelectMany(each => each.Params.GetProperty("events").EnumerateArray().Select(name => name.GetString()));
        Assert.DoesNotContain("log.entryAdded", subscribed);
        Assert.DoesNotContain("log", subscribed);
    }

    [Fact]
    public async Task Stops_reporting_for_a_context_a_session_or_a_frame_once_it_is_gone_on_Chromium()
    {
        var fake = await Fake.StartAsync();
        var worker = await fake.StartedWorkerAsync();
        var heard = new Heard();
        await worker.OpenSurfaceAsync(Fake.Listening(heard));
        fake.Emit("browsingContext.contextCreated", FrameOf("frame", "uc1", "tab2"));
        fake.CreatedIn("session-tab2", 1, "tab2");
        fake.CreatedIn("session-tab2", 2, "tab2");
        fake.CreatedIn("session-tab2", 3, "frame");
        fake.AttachedIn("session-tab2", "session-worker", "worker", "tab2");
        fake.Emit(
            "goog:cdp.Runtime.executionContextDestroyed",
            """{"event":"Runtime.executionContextDestroyed","session":"session-tab2","params":{"executionContextId":2,"executionContextUniqueId":"u2"}}"""
        );
        fake.Emit(
            "goog:cdp.Target.detachedFromTarget",
            """{"event":"Target.detachedFromTarget","session":"session-tab2","params":{"sessionId":"session-worker"}}"""
        );
        fake.Emit("browsingContext.contextDestroyed", FrameOf("frame", "uc1", "tab2"));
        fake.LogIn("session-tab2", 1, "log", "still here");
        fake.LogIn("session-tab2", 2, "log", "from a destroyed context");
        fake.LogIn("session-tab2", 3, "log", "from a removed frame");
        fake.LogIn("session-worker", 1, "log", "from a finished worker");
        // A reload clears every context of the tab's session.
        fake.Emit(
            "goog:cdp.Runtime.executionContextsCleared",
            """{"event":"Runtime.executionContextsCleared","session":"session-tab2","params":{}}"""
        );
        fake.LogIn("session-tab2", 1, "log", "from before the reload");
        // The settling line comes from a context of another session, which the clear left alone.
        fake.CreatedIn("session-tab2-again", 1, "tab2");
        Assert.Equal(
            [new EngineEvent.Console(AppLogLevel.Info, "still here")],
            await SettledAsync(fake, heard, "session-tab2-again", 1)
        );
    }

    [Fact]
    public async Task Stops_reporting_for_the_frames_and_workers_of_a_closed_tab_which_go_with_it_unannounced_on_Chromium()
    {
        var fake = await Fake.StartAsync();
        var worker = await fake.StartedWorkerAsync();
        var heard = new Heard();
        await worker.OpenSurfaceAsync(Fake.Listening(heard));
        fake.Emit("browsingContext.contextCreated", FrameOf("frame", "uc1", "tab2"));
        fake.Emit("browsingContext.contextCreated", FrameOf("nested", "uc1", "frame"));
        fake.CreatedIn("session-tab2", 1, "tab2");
        fake.CreatedIn("session-tab2", 2, "frame");
        fake.CreatedIn("session-nested", 1, "nested");
        fake.AttachedIn("session-nested", "session-worker", "worker", "nested");
        fake.Emit("browsingContext.contextDestroyed", Fake.TopLevel("tab2", "uc1"));
        fake.LogIn("session-tab2", 2, "log", "from a frame of the closed tab");
        fake.LogIn("session-nested", 1, "log", "from a frame in another process");
        fake.LogIn("session-worker", 1, "log", "from a worker of that frame");
        // Nothing of the closed tab reports, so the settling line comes from a tab opened after it.
        var next = await worker.OpenSurfaceAsync(Fake.Listening(heard));
        var tab = next.OpenTabs()[0].Context;
        fake.CreatedIn("session-next", 1, tab);
        Assert.Empty(await SettledAsync(fake, heard, "session-next", 1));
    }

    [Fact]
    public async Task Reports_what_a_page_logged_from_log_entryAdded_on_Firefox()
    {
        var fake = await Fake.StartAsync(BrowserName.Firefox);
        var worker = await fake.StartedWorkerAsync(new BidiOptions { Browser = BrowserName.Firefox });
        var heard = new Heard();
        await worker.OpenSurfaceAsync(Fake.Listening(heard));
        fake.Emit(
            "log.entryAdded",
            """{"type":"console","level":"warn","text":"careful","source":{"realm":"r","context":"tab2"},"timestamp":0,"method":"warn","args":[]}"""
        );
        fake.Emit(
            "log.entryAdded",
            """{"type":"javascript","level":"error","text":"TypeError: x is undefined","source":{"realm":"r","context":"tab2"},"timestamp":0}"""
        );
        await Fake.WaitForAsync(() => heard.Events.Count >= 2);
        Assert.Equal(
            [
                new EngineEvent.Console(AppLogLevel.Warning, "careful"),
                new EngineEvent.PageError("TypeError: x is undefined"),
            ],
            heard.Events
        );
        Assert.Contains(
            "log.entryAdded",
            fake.Calls("session.subscribe")
                .SelectMany(each => each.Params.GetProperty("events").EnumerateArray().Select(name => name.GetString()))
        );
    }

    /// <summary>A frame context <paramref name="context"/> created under <paramref name="parent"/>. Upstream writes <c>{ ...topLevel(context, userContext), parent }</c>.</summary>
    private static string FrameOf(string context, string userContext, string parent) =>
        Fake.TopLevel(context, userContext)
            .Replace("\"parent\":null", $"\"parent\":\"{parent}\"", StringComparison.Ordinal);

    private const string Request =
        """{"request":"r1","url":"http://app/api","method":"GET","headers":[],"cookies":[],"headersSize":0,"bodySize":0,"destination":"","initiatorType":null,"timings":{"timeOrigin":0,"requestTime":0,"redirectStart":0,"redirectEnd":0,"fetchStart":0,"dnsStart":0,"dnsEnd":0,"connectStart":0,"connectEnd":0,"tlsStart":0,"requestStart":0,"responseStart":0,"responseEnd":0}}""";

    private static string Response(int status) =>
        "{\"url\":\"http://app/api\",\"protocol\":\"http/1.1\",\"status\":"
        + status.ToString(System.Globalization.CultureInfo.InvariantCulture)
        + ",\"statusText\":\"\",\"fromCache\":false,\"headers\":[],\"mimeType\":\"\",\"bytesReceived\":0,\"headersSize\":0,\"bodySize\":0,\"content\":{\"size\":0}}";

    private static string Network(string context, string tail) =>
        "{\"context\":\""
        + context
        + "\",\"isBlocked\":false,\"navigation\":null,\"redirectCount\":0,\"request\":"
        + Request
        + ",\"timestamp\":0,"
        + tail
        + "}";

    [Fact]
    public async Task Reports_a_failed_request_and_an_error_status_to_the_handle_whose_tab_sent_it()
    {
        var fake = await Fake.StartAsync();
        var heard = new Heard();
        await fake.StartedAsync(heard: heard);
        string Completed(int status) => Network("tab2", "\"response\":" + Response(status));
        string Failed(string context, string error) => Network(context, "\"errorText\":\"" + error + "\"");
        fake.Emit("network.responseCompleted", Completed(200));
        fake.Emit("network.responseCompleted", Completed(503));
        fake.Emit("network.fetchError", Failed("tab2", "net::ERR_CONNECTION_REFUSED"));
        fake.Emit("network.fetchError", Failed("elsewhere", "net::ERR_FAILED"));
        await Fake.WaitForAsync(() => heard.Events.Count >= 2);
        await Task.Delay(50);
        Assert.Equal(
            [
                new EngineEvent.Network("GET", "http://app/api", 503),
                new EngineEvent.Network("GET", "http://app/api", Error: "net::ERR_CONNECTION_REFUSED"),
            ],
            heard.Events
        );
    }

    private static string Prompt(string message, string type) =>
        $$"""{"context":"tab2","handler":"ignore","message":"{{message}}","type":"{{type}}","userContext":"uc1"}""";

    private static void AnswerTitleAndTree(FakeBrowserSession fake)
    {
        fake.Answer(
            "browsingContext.getTree",
            FakeAnswer.Success(
                """{"contexts":[{"context":"tab2","url":"http://app/","userContext":"uc1","children":[],"clientWindow":"w","parent":null,"originalOpener":null}]}"""
            )
        );
        fake.Answer(
            "script.evaluate",
            FakeAnswer.Success("""{"type":"success","result":{"type":"string","value":"T"},"realm":"r"}""")
        );
    }

    [Fact]
    public async Task Reports_an_unhandled_dialog_as_an_error_event_at_once_leaves_the_next_step_to_core_and_flushes_a_running_handler_without_throwing()
    {
        var fake = await Fake.StartAsync();
        var heard = new Heard();
        var surface = await fake.StartedAsync(heard: heard);
        fake.Emit("browsingContext.userPromptOpened", Prompt("are you sure?", "confirm"));
        await Fake.WaitForAsync(() => fake.Calls("browsingContext.handleUserPrompt").Count == 1);
        await surface.FlushAsync(Fake.Operation());
        var reported = Assert.IsType<EngineException>(Assert.Single(heard.Errors));
        Assert.Equal("INVALID_STATE", reported.Code);
        Assert.Equal("unhandled confirm dialog: are you sure?", reported.Message);
        Assert.Equal(
            [false],
            fake.Calls("browsingContext.handleUserPrompt")
                .Select(each => each.Params.GetProperty("accept").GetBoolean())
        );

        // The next step runs as it would have.
        AnswerTitleAndTree(fake);
        Assert.Single(await surface.ListScreensAsync(Fake.Operation()));

        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = false;
        surface.OnDialog(
            new Func<Dialog, Task>(async dialog =>
            {
                started = true;
                await release.Task;
                throw new InvalidOperationException($"the handler broke on {dialog.Message}");
            })
        );
        fake.Emit("browsingContext.userPromptOpened", Prompt("again", "alert"));
        await Fake.WaitForAsync(() => started);
        var flushing = surface.FlushAsync(Fake.Operation());
        release.SetResult();
        await flushing;
        Assert.Equal(2, heard.Errors.Count);
        Assert.Matches("the handler broke on again", heard.Errors.Last().ToString());
    }

    [Fact]
    public async Task Partial_Fails_every_call_of_a_handle_whose_browser_went_away_and_says_so_on_its_events()
    {
        var fake = await Fake.StartAsync();
        var heard = new Heard();
        var surface = await fake.StartedAsync(heard: heard);

        // The reason is the library's own: a test cannot name it as upstream's `shutDown('the browser crashed')` does.
        await fake.ShutDownAsync();
        await Fake.WaitForAsync(() => heard.Events.OfType<EngineEvent.System>().Any());
        var lost = heard.Events.OfType<EngineEvent.System>().Single();
        Assert.Equal(AppLogLevel.Error, lost.Level);
        Assert.StartsWith("the browser went away: ", lost.Text, StringComparison.Ordinal);
        var reason = lost.Text["the browser went away: ".Length..];
        var failure = await Rejects(() => surface.OpenTabAsync(Fake.Operation()), "INVALID_STATE");
        Assert.Contains(reason, failure.Message, StringComparison.Ordinal);
    }
}

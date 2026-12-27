// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Text.RegularExpressions;
using ElectronTestbed.E2ETests.Fixtures;

namespace ElectronTestbed.E2ETests.Fixture;

/// <summary>Upstream's <c>describe('expect(screen) and the fixture\'s waits')</c> of <c>apps/electron-testbed/tests/fixture.e2e.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class ExpectScreenAndTheFixturesWaitsTests : TestbedTest
{
    private static ElectronExpectOptions Within(int milliseconds) =>
        new() { Timeout = TimeSpan.FromMilliseconds(milliseconds) };

    // The test.beforeEach of the describe.
    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await App.OpenAsync();
    }

    /// <summary>Leaves out the check that a <c>RegExp</c> of another realm (<c>runInNewContext</c>) is a pattern too: .NET has one <c>Regex</c> type.</summary>
    [Fact]
    public async Task Partial_waits_for_the_screens_URL_and_title_and_says_what_it_saw_when_they_never_come()
    {
        var here = await Screen.Members<ElectronScreenMembers>().UrlAsync();
        var controls = Regex.Replace(here, @"index\.html\z", "controls.html");
        await ExpectScreen(Screen).ToHaveUrlAsync(new Regex(@"app/index\.html\z"));
        await ExpectScreen(Screen).ToHaveUrlAsync(here);
        await ExpectScreen(Screen).Not.ToHaveUrlAsync(controls);
        // A string with a scheme and no host is the URL it parses to alone, never a path under the window's own.
        await ExpectScreen(Screen).Not.ToHaveUrlAsync("file:index.html");
        await ExpectScreen(Screen)
            .ToHaveUrlAsync(new Regex(@"APP/INDEX\.HTML\z"), new ElectronUrlExpectOptions { IgnoreCase = true });
        await ExpectScreen(Screen).Not.ToHaveUrlAsync(new Regex(@"APP/INDEX\.HTML\z"));
        await ExpectScreen(Screen).ToHaveTitleAsync("Sign In");
        // A string is the whole title, not a part of it.
        await ExpectScreen(Screen).Not.ToHaveTitleAsync("Sign");
        await ExpectScreen(Screen).Not.ToHaveTitleAsync("Controls");
        // The title stays, so its negation fails at the deadline rather than on a read the deadline cut short.
        var stays = await RefusedAsync(() => ExpectScreen(Screen).Not.ToHaveTitleAsync("Sign In", Within(300)));
        Assert.Equal("ASSERTION_FAILED", stays.Code);
        Assert.Contains("observed: title \"Sign In\"", stays.Message, StringComparison.Ordinal);
        // The wait goes on through the page load, to the absolute URL it names.
        var opened = ElectronApp.EvaluateAsync("() => globalThis.testbedOpen('controls.html')");
        await Screen.Members<ElectronScreenMembers>().WaitForUrlAsync(controls);
        await opened;
        await ExpectScreen(Screen).ToHaveTitleAsync(new Regex("^Contr"));
        var controlsTitle = await RefusedAsync(() => ExpectScreen(Screen).ToHaveTitleAsync("Sign In", Within(300)));
        Assert.Equal("ASSERTION_FAILED", controlsTitle.Code);
        Assert.Contains("observed: title \"Controls\"", controlsTitle.Message, StringComparison.Ordinal);
        var never = await RefusedAsync(() =>
            Screen.Members<ElectronScreenMembers>().WaitForUrlAsync(here, TimeSpan.FromMilliseconds(300))
        );
        Assert.Equal("ASSERTION_FAILED", never.Code);
        Assert.Contains("controls.html", never.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Leaves out the three options the port's types do not take, which upstream refuses at run time: <c>ignoreCase: 'yes'</c> on
    /// <c>toHaveURL</c>, <c>ignoreCase</c> on <c>waitForURL</c>, and <c>ignoreCase</c> on <c>toHaveTitle</c>.
    /// </summary>
    [Fact]
    public async Task Partial_refuses_a_URL_with_nothing_to_resolve_against_and_an_option_it_does_not_take()
    {
        // An Electron app has no base URL, and the window's own moves with the wait.
        foreach (var relative in new[] { "index.html", "sub/page.html", "/index.html", "" })
        {
            var expected = await RefusedAsync(() => ExpectScreen(Screen).ToHaveUrlAsync(relative));
            Assert.Equal("INVALID_ARGUMENT", expected.Code);
            Assert.Contains("absolute URL", expected.Message, StringComparison.Ordinal);
            Assert.Equal(
                "INVALID_ARGUMENT",
                (await RefusedAsync(() => Screen.Members<ElectronScreenMembers>().WaitForUrlAsync(relative))).Code
            );
        }
    }

    [Fact]
    public async Task Reads_the_OS_windows_title_for_a_document_with_none()
    {
        await ElectronApp.EvaluateAsync(
            """
            ({ BrowserWindow }) => {
              const untitled = new BrowserWindow({ show: false, title: 'Inspector' });
              untitled.on('page-title-updated', (event) => event.preventDefault());
              void untitled.loadURL('data:text/html,<h1>No title</h1>');
            }
            """
        );
        var inspector = await ScreenContext.WaitForScreenAsync(new ScreenMatcher { Title = "Inspector" });
        await ExpectScreen(inspector).ToHaveTitleAsync("Inspector");
    }

    [Fact]
    public async Task Waits_for_the_OS_windows_title_when_the_main_process_answers_late()
    {
        await ElectronApp.EvaluateAsync(
            """
            ({ BrowserWindow }) => {
              const untitled = new BrowserWindow({ show: false, title: 'Inspector' });
              untitled.on('page-title-updated', (event) => event.preventDefault());
              const getTitle = untitled.getTitle.bind(untitled);
              let slow = false;
              globalThis.slowTitleOnce = () => {
                slow = true;
              };
              untitled.getTitle = () => {
                if (slow) {
                  slow = false;
                  const until = Date.now() + 1500;
                  while (Date.now() < until);
                }
                return getTitle();
              };
              void untitled.loadURL('data:text/html,<h1>No title</h1>');
            }
            """
        );
        var inspector = await ScreenContext.WaitForScreenAsync(new ScreenMatcher { Title = "Inspector" });
        await ElectronApp.EvaluateAsync("() => globalThis.slowTitleOnce()");
        // The main process answers after a second and a half: until then the window has no title to compare, not an empty one.
        var failure = await RefusedAsync(() => ExpectScreen(inspector).Not.ToHaveTitleAsync("Inspector", Within(3000)));
        Assert.Equal("ASSERTION_FAILED", failure.Code);
        Assert.Contains("observed: title \"Inspector\"", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Keeps_a_pending_title_assertion_on_its_screen_when_another_window_becomes_active()
    {
        await ElectronApp.EvaluateAsync(
            "({ BrowserWindow }) => { void new BrowserWindow({ show: false, title: 'Secondary' }).loadURL('data:text/html,<title>Secondary</title>'); }"
        );
        var secondary = await ScreenContext.WaitForScreenAsync(new ScreenMatcher { Title = "Secondary" });
        // The first window's title takes 800 ms to read, and is the one asked for.
        await Screen
            .Members<ElectronScreenMembers>()
            .EvaluateAsync(
                """
                () => {
                  Object.defineProperty(globalThis.document, 'title', {
                    get: () => {
                      const until = Date.now() + 800;
                      while (Date.now() < until);
                      return 'Late Primary';
                    },
                  });
                }
                """
            );
        var waiting = ExpectScreen(Screen).ToHaveTitleAsync("Late Primary", Within(3000));
        await secondary.ActivateAsync();
        await waiting;
        await ExpectScreen(secondary).ToHaveTitleAsync("Secondary");
    }

    [Fact]
    public async Task Reads_a_second_screen_without_waiting_for_the_first_renderer()
    {
        await ElectronApp.EvaluateAsync(
            "({ BrowserWindow }) => { void new BrowserWindow({ show: false, title: 'Secondary' }).loadURL('data:text/html,<title>Secondary</title>'); }"
        );
        var secondary = await ScreenContext.WaitForScreenAsync(new ScreenMatcher { Title = "Secondary" });
        // The first window's title takes longer to read than the whole assertion may take.
        await Screen
            .Members<ElectronScreenMembers>()
            .EvaluateAsync(
                """
                () => {
                  Object.defineProperty(globalThis.document, 'title', {
                    get: () => {
                      const until = Date.now() + 3000;
                      while (Date.now() < until);
                      return 'Slow Primary';
                    },
                  });
                }
                """
            );
        await ExpectScreen(secondary).ToHaveTitleAsync("Secondary", Within(1500));
    }

    [Fact]
    public async Task Fails_a_URL_assertion_after_an_unanswered_dialog()
    {
        await Screen
            .Members<ElectronScreenMembers>()
            .EvaluateAsync("() => { setTimeout(() => globalThis.confirm('Sure?'), 0); }");
        await Expect
            .Poll(async () =>
                (await RefusedAsync(() => ExpectScreen(Screen).ToHaveUrlAsync(new Regex(@"index\.html\z")))).ToString()
            )
            .ToSatisfyAsync(
                text => text.Contains("unhandled confirm dialog: Sure?", StringComparison.Ordinal),
                "containing the unhandled dialog"
            );
        await ExpectScreen(Screen).ToHaveUrlAsync(new Regex(@"index\.html\z"));
    }

    [Fact]
    public async Task Waits_through_the_window_closing_while_the_app_opens_another()
    {
        var waiting = Screen
            .Members<ElectronScreenMembers>()
            .WaitForUrlAsync(new Regex(@"controls\.html\z"), TimeSpan.FromSeconds(5));
        await ElectronApp.EvaluateAsync(
            """
            ({ app, BrowserWindow }) => {
              app.removeAllListeners('window-all-closed');
              BrowserWindow.getAllWindows()[0]?.close();
              setTimeout(() => {
                void new BrowserWindow({ show: false });
                void globalThis.testbedOpen('controls.html');
              }, 300);
            }
            """
        );
        await waiting;
    }

    [Fact]
    public async Task Fails_a_wait_on_a_dialog_that_opens_under_it()
    {
        var started = Stopwatch.StartNew();
        var waiting = RefusedAsync(() => ExpectScreen(Screen).ToHaveTitleAsync("Never", Within(10_000)));
        await Screen
            .Members<ElectronScreenMembers>()
            .EvaluateAsync("() => { setTimeout(() => globalThis.confirm('Later?'), 0); }");
        Assert.Contains("unhandled confirm dialog: Later?", (await waiting).ToString(), StringComparison.Ordinal);
        Assert.True(started.Elapsed < TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Says_a_crashed_windows_title_and_classes_cannot_be_read_and_reads_the_title_again_once_the_app_reloads_it()
    {
        var started = Stopwatch.StartNew();
        var waiting = RefusedAsync(() => ExpectScreen(Screen).Not.ToHaveTitleAsync("Sign In", Within(20_000)));
        await ElectronApp.EvaluateAsync(
            "({ BrowserWindow }) => BrowserWindow.getAllWindows()[0]?.webContents.forcefullyCrashRenderer()"
        );
        // The crash ends the wait that was running, and one that starts after it, each after a moment for a reload.
        var ended = await waiting;
        Assert.Equal("APP_NOT_OPEN", ended.Code);
        Assert.Contains("renderer crashed", ended.Message, StringComparison.Ordinal);
        var later = await RefusedAsync(() => ExpectScreen(Screen).ToHaveTitleAsync("Sign In", Within(20_000)));
        Assert.Equal("APP_NOT_OPEN", later.Code);
        Assert.Contains("renderer crashed", later.Message, StringComparison.Ordinal);
        Assert.True(started.Elapsed < TimeSpan.FromSeconds(10));
        // A class read goes through the same wait, and ends the same way.
        var classRead = await RefusedAsync(() =>
            ExpectScreen(Screen)
                .ToHaveClassAsync(Screen.Members<ElectronScreenMembers>().Locator("body"), "x", Within(20_000))
        );
        Assert.Equal("APP_NOT_OPEN", classRead.Code);
        Assert.Contains("renderer crashed", classRead.Message, StringComparison.Ordinal);
        // Reloaded, as the error says to: the wait goes on to the page that loads.
        await ElectronApp.EvaluateAsync(
            "({ BrowserWindow }) => BrowserWindow.getAllWindows()[0]?.webContents.reload()"
        );
        await ExpectScreen(Screen).ToHaveTitleAsync("Sign In", Within(5000));
    }

    [Fact]
    public async Task Fails_on_a_dialog_that_opens_while_the_title_is_read()
    {
        await Screen
            .Members<ElectronScreenMembers>()
            .EvaluateAsync(
                """
                () => {
                  const page = globalThis;
                  const real = Object.getOwnPropertyDescriptor(page.Document.prototype, 'title');
                  let asked = false;
                  Object.defineProperty(page.document, 'title', {
                    configurable: true,
                    get() {
                      if (!asked) {
                        asked = true;
                        page.confirm('During title read?');
                      }
                      return real?.get?.call(page.document);
                    },
                  });
                }
                """
            );
        // The title is the one asked for, and the dialog its read opened is still this step's failure.
        Assert.Contains(
            "unhandled confirm dialog: During title read?",
            (await RefusedAsync(() => ExpectScreen(Screen).ToHaveTitleAsync("Sign In")))?.ToString(),
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Ends_a_wait_at_once_when_the_app_quits_under_it()
    {
        var started = Stopwatch.StartNew();
        var waiting = RefusedAsync(() =>
            Screen
                .Members<ElectronScreenMembers>()
                .WaitForUrlAsync(new Regex(@"never\.html\z"), TimeSpan.FromSeconds(20))
        );
        await FailureAsync(() => ElectronApp.EvaluateAsync("({ app }) => app.quit()"));
        Assert.Equal("APP_NOT_OPEN", (await waiting).Code);
        Assert.True(started.Elapsed < TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task Ends_a_popup_URL_wait_and_rejects_title_reads_when_the_app_quits()
    {
        var popup = await ScreenContext.WaitForScreenAsync(() =>
            Screen.GetByRole("button", "Open settings").TapAsync()
        );
        var waiting = RefusedAsync(() =>
            popup
                .Members<ElectronScreenMembers>()
                .WaitForUrlAsync(new Regex(@"never\.html\z"), TimeSpan.FromSeconds(20))
        );
        await FailureAsync(() => ElectronApp.EvaluateAsync("({ app }) => app.quit()"));
        Assert.Equal("APP_NOT_OPEN", (await waiting).Code);
        Assert.Empty(await ScreenContext.ScreensAsync());
        Assert.True(await ScreenContext.Screen.IsClosedAsync());
        var quit = await RefusedAsync(() => ScreenContext.Screen.TitleAsync());
        Assert.Equal("APP_NOT_OPEN", quit.Code);
        Assert.Contains("quit on its own", quit.Message, StringComparison.Ordinal);
        Assert.Equal("APP_NOT_OPEN", (await RefusedAsync(() => popup.TitleAsync())).Code);
        await App.OpenAsync();
        Assert.Equal("Sign In", await ScreenContext.Screen.TitleAsync());
        Assert.Equal("ACTION_FAILED", (await RefusedAsync(() => popup.TitleAsync())).Code);
    }

    [Fact]
    public async Task Waits_for_an_elements_class()
    {
        await ElectronApp.EvaluateAsync("() => globalThis.testbedOpen('controls.html')");
        await Expect.That(Screen.GetByRole("heading", "Controls")).ToBeVisibleAsync();
        var scan = Screen.GetByTestId("glyph-button");
        await ExpectScreen(Screen)
            .ToHaveClassAsync(Screen.Members<ElectronScreenMembers>().Locator("i.glyph"), "glyph");
        await ExpectScreen(Screen)
            .ToHaveClassAsync(Screen.Members<ElectronScreenMembers>().Locator("i.glyph"), new Regex("^gly"));
        await ExpectScreen(Screen).Not.ToHaveClassAsync(scan, "glyph");
        // An element with no class attribute has no class list, which the empty one does not match.
        var empty = await RefusedAsync(() => ExpectScreen(Screen).ToHaveClassAsync(scan, "", Within(300)));
        Assert.Equal("ASSERTION_FAILED", empty.Code);
        Assert.Contains("observed: no class attribute", empty.Message, StringComparison.Ordinal);
        // It polls: the page sets the class a moment later.
        await Screen
            .Members<ElectronScreenMembers>()
            .EvaluateAsync(
                """
                () => {
                  setTimeout(() => {
                    globalThis.document.querySelector('[data-testid="glyph-button"]').className = 'dimmed  busy';
                  }, 200);
                }
                """
            );
        await ExpectScreen(Screen).ToHaveClassAsync(scan, "dimmed busy");
        // A string is the whole class list, not one of its classes.
        await ExpectScreen(Screen).Not.ToHaveClassAsync(scan, "dimmed");
        // A node that never comes is the assertion's failure; several are the locator's.
        var none = await RefusedAsync(() =>
            ExpectScreen(Screen)
                .ToHaveClassAsync(Screen.Members<ElectronScreenMembers>().Locator(".no-such"), "x", Within(300))
        );
        Assert.Equal("ASSERTION_FAILED", none.Code);
        Assert.Contains("observed: no node", none.Message, StringComparison.Ordinal);
        Assert.Equal(
            "LOCATOR_AMBIGUOUS",
            (
                await RefusedAsync(() =>
                    ExpectScreen(Screen)
                        .ToHaveClassAsync(Screen.Members<ElectronScreenMembers>().Locator("button"), "x")
                )
            ).Code
        );
    }
}

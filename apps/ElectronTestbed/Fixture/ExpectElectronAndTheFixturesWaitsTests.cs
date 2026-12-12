// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Text.RegularExpressions;
using ElectronTestbed.E2ETests.Fixtures;

namespace ElectronTestbed.E2ETests.Fixture;

/// <summary>Upstream's <c>describe('expect(electron) and the fixture\'s waits')</c> of <c>apps/electron-testbed/tests/fixture.e2e.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class ExpectElectronAndTheFixturesWaitsTests : TestbedTest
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
    public async Task Partial_waits_for_the_active_windows_URL_and_title_and_says_what_it_saw_when_they_never_come()
    {
        var here = await (await ActiveScreenAsync()).Members<ElectronScreenMembers>().UrlAsync();
        var controls = Regex.Replace(here, @"index\.html\z", "controls.html");
        await ElectronContext.Expect.ToHaveUrlAsync(new Regex(@"app/index\.html\z"));
        await ElectronContext.Expect.ToHaveUrlAsync(here);
        await ElectronContext.Expect.Not.ToHaveUrlAsync(controls);
        // A string with a scheme and no host is the URL it parses to alone, never a path under the window's own.
        await ElectronContext.Expect.Not.ToHaveUrlAsync("file:index.html");
        await ElectronContext.Expect.ToHaveUrlAsync(
            new Regex(@"APP/INDEX\.HTML\z"),
            new ElectronUrlExpectOptions { IgnoreCase = true }
        );
        await ElectronContext.Expect.Not.ToHaveUrlAsync(new Regex(@"APP/INDEX\.HTML\z"));
        await ElectronContext.Expect.ToHaveTitleAsync("Sign In");
        // A string is the whole title, not a part of it.
        await ElectronContext.Expect.Not.ToHaveTitleAsync("Sign");
        await ElectronContext.Expect.Not.ToHaveTitleAsync("Controls");
        // The title stays, so its negation fails at the deadline rather than on a read the deadline cut short.
        var stays = await RefusedAsync(() => ElectronContext.Expect.Not.ToHaveTitleAsync("Sign In", Within(300)));
        Assert.Equal("ASSERTION_FAILED", stays.Code);
        Assert.Contains("observed: title \"Sign In\"", stays.Message, StringComparison.Ordinal);
        // The wait goes on through the page load, to the absolute URL it names.
        var opened = ElectronContext.EvaluateAsync("() => globalThis.testbedOpen('controls.html')");
        await ElectronContext.WaitForUrlAsync(controls);
        await opened;
        await ElectronContext.Expect.ToHaveTitleAsync(new Regex("^Contr"));
        var controlsTitle = await RefusedAsync(() => ElectronContext.Expect.ToHaveTitleAsync("Sign In", Within(300)));
        Assert.Equal("ASSERTION_FAILED", controlsTitle.Code);
        Assert.Contains("observed: title \"Controls\"", controlsTitle.Message, StringComparison.Ordinal);
        var never = await RefusedAsync(() => ElectronContext.WaitForUrlAsync(here, TimeSpan.FromMilliseconds(300)));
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
            var expected = await RefusedAsync(() => ElectronContext.Expect.ToHaveUrlAsync(relative));
            Assert.Equal("INVALID_ARGUMENT", expected.Code);
            Assert.Contains("absolute URL", expected.Message, StringComparison.Ordinal);
            Assert.Equal(
                "INVALID_ARGUMENT",
                (await RefusedAsync(() => ElectronContext.WaitForUrlAsync(relative))).Code
            );
        }
    }

    [Fact]
    public async Task Reads_the_OS_windows_title_for_a_document_with_none()
    {
        await ElectronContext.EvaluateAsync(
            """
            ({ BrowserWindow }) => {
              const untitled = new BrowserWindow({ show: false, title: 'Inspector' });
              untitled.on('page-title-updated', (event) => event.preventDefault());
              void untitled.loadURL('data:text/html,<h1>No title</h1>');
            }
            """
        );
        await (await ScreenContext.WaitForScreenAsync(new ScreenMatcher { Title = "Inspector" })).ActivateAsync();
        await ElectronContext.Expect.ToHaveTitleAsync("Inspector");
    }

    [Fact]
    public async Task Waits_for_the_OS_windows_title_when_the_main_process_answers_late()
    {
        await ElectronContext.EvaluateAsync(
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
        await (await ScreenContext.WaitForScreenAsync(new ScreenMatcher { Title = "Inspector" })).ActivateAsync();
        await ElectronContext.EvaluateAsync("() => globalThis.slowTitleOnce()");
        // The main process answers after a second and a half: until then the window has no title to compare, not an empty one.
        var failure = await RefusedAsync(() => ElectronContext.Expect.Not.ToHaveTitleAsync("Inspector", Within(3000)));
        Assert.Equal("ASSERTION_FAILED", failure.Code);
        Assert.Contains("observed: title \"Inspector\"", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reads_the_title_of_the_window_that_is_active_when_the_read_answers()
    {
        await ElectronContext.EvaluateAsync(
            "({ BrowserWindow }) => { void new BrowserWindow({ show: false, title: 'Secondary' }).loadURL('data:text/html,<title>Secondary</title>'); }"
        );
        var secondary = await ScreenContext.WaitForScreenAsync(new ScreenMatcher { Title = "Secondary" });
        // The first window's title takes 800 ms to read, and is the one asked for.
        await (await ActiveScreenAsync())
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
        var waiting = RefusedAsync(() => ElectronContext.Expect.ToHaveTitleAsync("Late Primary", Within(3000)));
        await secondary.ActivateAsync();
        // The read of the first window answers after the other became active: it is not the active window's title.
        var failure = await waiting;
        Assert.Equal("ASSERTION_FAILED", failure.Code);
        Assert.Contains("observed: title \"Secondary\"", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reads_the_window_that_became_active_without_waiting_for_the_read_of_the_one_before()
    {
        await ElectronContext.EvaluateAsync(
            "({ BrowserWindow }) => { void new BrowserWindow({ show: false, title: 'Secondary' }).loadURL('data:text/html,<title>Secondary</title>'); }"
        );
        var secondary = await ScreenContext.WaitForScreenAsync(new ScreenMatcher { Title = "Secondary" });
        // The first window's title takes longer to read than the whole assertion may take.
        await (await ActiveScreenAsync())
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
        var waiting = ElectronContext.Expect.ToHaveTitleAsync("Secondary", Within(1500));
        await secondary.ActivateAsync();
        await waiting;
    }

    [Fact]
    public async Task Fails_on_a_dialog_nothing_answered_as_any_step_does()
    {
        await (await ActiveScreenAsync())
            .Members<ElectronScreenMembers>()
            .EvaluateAsync("() => { setTimeout(() => globalThis.confirm('Sure?'), 0); }");
        await Expect
            .Poll(async () =>
                (
                    await RefusedAsync(() => ElectronContext.Expect.ToHaveUrlAsync(new Regex(@"index\.html\z")))
                ).ToString()
            )
            .ToSatisfyAsync(
                text => text.Contains("unhandled confirm dialog: Sure?", StringComparison.Ordinal),
                "containing the unhandled dialog"
            );
        await ElectronContext.Expect.ToHaveUrlAsync(new Regex(@"index\.html\z"));
    }

    [Fact]
    public async Task Waits_through_the_window_closing_while_the_app_opens_another()
    {
        var waiting = ElectronContext.WaitForUrlAsync(new Regex(@"controls\.html\z"), TimeSpan.FromSeconds(5));
        await ElectronContext.EvaluateAsync(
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
        var waiting = RefusedAsync(() => ElectronContext.Expect.ToHaveTitleAsync("Never", Within(10_000)));
        await (await ActiveScreenAsync())
            .Members<ElectronScreenMembers>()
            .EvaluateAsync("() => { setTimeout(() => globalThis.confirm('Later?'), 0); }");
        Assert.Contains("unhandled confirm dialog: Later?", (await waiting).ToString(), StringComparison.Ordinal);
        Assert.True(started.Elapsed < TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Says_a_crashed_windows_title_and_classes_cannot_be_read_and_reads_the_title_again_once_the_app_reloads_it()
    {
        var started = Stopwatch.StartNew();
        var waiting = RefusedAsync(() => ElectronContext.Expect.Not.ToHaveTitleAsync("Sign In", Within(20_000)));
        await ElectronContext.EvaluateAsync(
            "({ BrowserWindow }) => BrowserWindow.getAllWindows()[0]?.webContents.forcefullyCrashRenderer()"
        );
        // The crash ends the wait that was running, and one that starts after it, each after a moment for a reload.
        var ended = await waiting;
        Assert.Equal("APP_NOT_OPEN", ended.Code);
        Assert.Contains("renderer crashed", ended.Message, StringComparison.Ordinal);
        var later = await RefusedAsync(() => ElectronContext.Expect.ToHaveTitleAsync("Sign In", Within(20_000)));
        Assert.Equal("APP_NOT_OPEN", later.Code);
        Assert.Contains("renderer crashed", later.Message, StringComparison.Ordinal);
        Assert.True(started.Elapsed < TimeSpan.FromSeconds(10));
        // A class read goes through the same wait, and ends the same way.
        var classRead = await RefusedAsync(() =>
            ElectronContext.Expect.ToHaveClassAsync(
                ElectronContext.Screen.Members<ElectronScreenMembers>().Locator("body"),
                "x",
                Within(20_000)
            )
        );
        Assert.Equal("APP_NOT_OPEN", classRead.Code);
        Assert.Contains("renderer crashed", classRead.Message, StringComparison.Ordinal);
        // Reloaded, as the error says to: the wait goes on to the page that loads.
        await ElectronContext.EvaluateAsync(
            "({ BrowserWindow }) => BrowserWindow.getAllWindows()[0]?.webContents.reload()"
        );
        await ElectronContext.Expect.ToHaveTitleAsync("Sign In", Within(5000));
    }

    [Fact]
    public async Task Fails_on_a_dialog_that_opens_while_the_title_is_read()
    {
        await (await ActiveScreenAsync())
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
            (await RefusedAsync(() => ElectronContext.Expect.ToHaveTitleAsync("Sign In")))?.ToString(),
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Ends_a_wait_at_once_when_the_app_quits_under_it()
    {
        var started = Stopwatch.StartNew();
        var waiting = RefusedAsync(() =>
            ElectronContext.WaitForUrlAsync(new Regex(@"never\.html\z"), TimeSpan.FromSeconds(20))
        );
        await FailureAsync(() => ElectronContext.EvaluateAsync("({ app }) => app.quit()"));
        Assert.Equal("APP_NOT_OPEN", (await waiting).Code);
        Assert.True(started.Elapsed < TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task Waits_for_an_elements_class()
    {
        await ElectronContext.EvaluateAsync("() => globalThis.testbedOpen('controls.html')");
        await Expect.That(Screen.GetByRole("heading", "Controls")).ToBeVisibleAsync();
        var scan = Screen.GetByTestId("glyph-button");
        await ElectronContext.Expect.ToHaveClassAsync(
            ElectronContext.Screen.Members<ElectronScreenMembers>().Locator("i.glyph"),
            "glyph"
        );
        await ElectronContext.Expect.ToHaveClassAsync(
            ElectronContext.Screen.Members<ElectronScreenMembers>().Locator("i.glyph"),
            new Regex("^gly")
        );
        await ElectronContext.Expect.Not.ToHaveClassAsync(scan, "glyph");
        // An element with no class attribute has no class list, which the empty one does not match.
        var empty = await RefusedAsync(() => ElectronContext.Expect.ToHaveClassAsync(scan, "", Within(300)));
        Assert.Equal("ASSERTION_FAILED", empty.Code);
        Assert.Contains("observed: no class attribute", empty.Message, StringComparison.Ordinal);
        // It polls: the page sets the class a moment later.
        await (await ActiveScreenAsync())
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
        await ElectronContext.Expect.ToHaveClassAsync(scan, "dimmed busy");
        // A string is the whole class list, not one of its classes.
        await ElectronContext.Expect.Not.ToHaveClassAsync(scan, "dimmed");
        // A node that never comes is the assertion's failure; several are the locator's.
        var none = await RefusedAsync(() =>
            ElectronContext.Expect.ToHaveClassAsync(
                ElectronContext.Screen.Members<ElectronScreenMembers>().Locator(".no-such"),
                "x",
                Within(300)
            )
        );
        Assert.Equal("ASSERTION_FAILED", none.Code);
        Assert.Contains("observed: no node", none.Message, StringComparison.Ordinal);
        Assert.Equal(
            "LOCATOR_AMBIGUOUS",
            (
                await RefusedAsync(() =>
                    ElectronContext.Expect.ToHaveClassAsync(
                        ElectronContext.Screen.Members<ElectronScreenMembers>().Locator("button"),
                        "x"
                    )
                )
            ).Code
        );
    }
}

// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using E2E.Engine;
using Microsoft.Playwright;

namespace E2E.Tests.ClosingPopup;

/// <summary>
/// The pages and sessions of upstream <c>packages/web/tests/integration/closing-popup.test.ts</c>: its <c>ROUTES</c>, a TinySite server for
/// them, and the session helper the ported tests share.
/// </summary>
internal static class ClosingPopupPage
{
    public static readonly IReadOnlyDictionary<string, string> Pages = new Dictionary<string, string>
    {
        ["/opener"] = """
            <!doctype html>
            <button onclick="window.open('/popup', '_blank')">Open</button>
            <button onclick="window.open('/covered', '_blank')">Open covered</button>
            <button onclick="window.open('/disabled', '_blank')">Open disabled</button>
            <button onclick="window.open('/pointer', '_blank')">Open pointer</button>
            <label><input type="checkbox" checked><span role="switch" aria-checked="false">Stuck switch</span></label>
            """,
        ["/pointer"] = """
            <!doctype html>
            <style>body{margin:0}button{display:block;width:100px;height:40px}</style>
            <button onclick="window.close()">Close</button>
            <button onmousedown="window.close()">Close on press</button>
            """,
        ["/cleanup"] = """
            <!doctype html>
            <script>
              const active = new Set();
              window.changeListeners = () => active.size;
              const add = window.addEventListener.bind(window);
              const remove = window.removeEventListener.bind(window);
              window.addEventListener = (type, listener, options) => {
                if (type === 'change') active.add(listener);
                return add(type, listener, options);
              };
              window.removeEventListener = (type, listener, options) => {
                if (type === 'change') active.delete(listener);
                return remove(type, listener, options);
              };
            </script>
            <label><input type="checkbox" onclick="event.preventDefault(); window.during = changeListeners(); this.type = 'text'">Turns</label>
            """,
        ["/covered"] = """
            <!doctype html>
            <label><input type="checkbox" onmouseover="document.getElementById('cover').style.display = 'block'">Covered</label>
            <div id="cover" style="display:none;position:fixed;inset:0"></div>
            <script>setTimeout(() => window.close(), 1000)</script>
            """,
        ["/disabled"] = """
            <!doctype html>
            <label><input type="checkbox" disabled>Disabled</label>
            <script>setTimeout(() => window.close(), 1000)</script>
            """,
        ["/popup"] = """
            <!doctype html>
            <label><input type="checkbox" onchange="window.close()">Done</label>
            <label><input type="checkbox" onchange="window.close()"><span>Span done</span></label>
            <label><input type="radio" name="pick" onchange="window.close()">Radio done</label>
            <label><input type="checkbox" onchange="window.close()"><span role="switch" aria-checked="false">Switch done</span></label>
            <label><input type="checkbox" checked onchange="window.close()">Keep open</label>
            <label><input type="checkbox" onclick="event.preventDefault(); setTimeout(() => window.close(), 300)">Refuse</label>
            <label><input type="checkbox" onclick="event.preventDefault(); window.close()">Refuse now</label>
            <label><input type="checkbox" onchange="this.checked = false; window.close()">Revert</label>
            <label><input type="checkbox" class="window-revert">Revert on window</label>
            <label><input type="checkbox" onclick="this.dispatchEvent(new Event('change', { bubbles: true })); event.preventDefault(); window.close()">Send own change</label>
            <div id="host"></div>
            <script>
              window.addEventListener('change', (event) => {
                if (!event.target.classList.contains('window-revert')) return;
                event.target.checked = false;
                window.close();
              });
              document.getElementById('host').attachShadow({ mode: 'open' }).innerHTML =
                '<label><input type="checkbox" onchange="window.close()">Shadow done</label>';
            </script>
            """,
    };

    /// <summary>Upstream's <c>installed</c> of <c>BROWSERS</c>: whether Playwright has <paramref name="browser"/>'s executable; a test of one that is not installed returns at once, as upstream's <c>skipIf</c> skips it.</summary>
    public static async Task<bool> InstalledAsync(BrowserName browser)
    {
        if (browser == BrowserName.Chromium)
        {
            return true;
        }

        using var playwright = await Playwright.CreateAsync();
        var executable =
            browser == BrowserName.Firefox ? playwright.Firefox.ExecutablePath : playwright.Webkit.ExecutablePath;
        return File.Exists(executable);
    }

    /// <summary>A server for <paramref name="pages"/>; any other path answers 404.</summary>
    public static Task<TinySite> StartSiteAsync(
        IReadOnlyDictionary<string, string> pages,
        Func<HttpListenerContext, Task<bool>>? before = null
    ) =>
        TinySite.StartAsync(
            async context =>
            {
                if (before is not null && await before(context))
                {
                    return;
                }

                var found = pages.TryGetValue(context.Request.Url!.AbsolutePath, out var html);
                context.Response.StatusCode = found ? 200 : 404;
                await TinySite.RespondAsync(context, html ?? "not found");
            },
            extraHosts: ["localhost"]
        );

    /// <summary>Upstream's <c>launch(prepared)</c> over Chromium (<paramref name="connect"/> null) or a Chrome the test hosts.</summary>
    public static Task<E2ESession> StartSessionAsync(
        TinySite site,
        WebConnectOptions? connect = null,
        BrowserName browser = BrowserName.Chromium
    ) =>
        E2ESession.StartAsync(
            new E2ESessionOptions
            {
                EngineHandle = EngineHandleAdapter.ToHandle(
                    new WebEngine(
                        new WebEngineOptions
                        {
                            Headless = true,
                            Connect = connect,
                            BrowserName = browser,
                        }
                    )
                ),
                Model = new ScriptedModel(_ => throw new InvalidOperationException("no model call expected")),
                BaseUrl = site.Url,
                TestTitle = "closing popup",
                ActionTimeout = TimeSpan.FromSeconds(30),
                AssertionTimeout = TimeSpan.FromSeconds(5),
                TestTimeout = TimeSpan.FromSeconds(90),
                CacheEnabled = false,
                Trace = new ResolvedRecording(RecordingMode.Off, RecordingSource.Default),
            }
        );

    /// <summary>Upstream's <c>session.waitForScreen(() => session.screen.getByRole('button', name).click())</c>.</summary>
    public static Task<WindowScreen> OpenAsync(E2ESession session, string button) =>
        ((WindowContext)session.Context.Context!).WaitForScreenAsync(() =>
            session.Screen.GetByRole("button", button).ClickAsync()
        );

    public static async Task<int> ScreenCountAsync(E2ESession session) =>
        (await ((WindowContext)session.Context.Context!).ScreensAsync()).Count;

    /// <summary>The error <paramref name="action"/> fails with.</summary>
    public static Task<E2EException> FailureAsync(Func<Task> action) => Assert.ThrowsAnyAsync<E2EException>(action);

    /// <summary>The code of the error <paramref name="action"/> fails with.</summary>
    public static async Task<string> FailureCodeAsync(Func<Task> action) => (await FailureAsync(action)).Code;
}

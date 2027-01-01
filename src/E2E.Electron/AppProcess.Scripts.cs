// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Electron;

/// <summary>
/// The functions the app process runs in the main process, as source text: C# has no function to turn into source, as upstream's <c>fn.toString()</c>
/// does, so each is the JavaScript of the upstream function.
/// </summary>
internal sealed partial class AppProcess
{
    /// <summary>The variables of the run's environment an app is started with, by their upper-case names. Upstream's <c>INHERITED_ENV</c>.</summary>
    private static readonly HashSet<string> InheritedEnv = new(StringComparer.Ordinal)
    {
        "PATH",
        "HOME",
        "USER",
        "LOGNAME",
        "SHELL",
        "LANG",
        "LANGUAGE",
        "TZ",
        "TMPDIR",
        "TMP",
        "TEMP",
        "__CF_USER_TEXT_ENCODING",
        // A display to draw on, and the session it belongs to.
        "DISPLAY",
        "XAUTHORITY",
        "WAYLAND_DISPLAY",
        "XDG_RUNTIME_DIR",
        "XDG_SESSION_TYPE",
        "XDG_CURRENT_DESKTOP",
        "XDG_CONFIG_HOME",
        "XDG_DATA_HOME",
        "XDG_CACHE_HOME",
        "DBUS_SESSION_BUS_ADDRESS",
        // What Windows processes read to find the system and the user's profile.
        "SYSTEMROOT",
        "SYSTEMDRIVE",
        "WINDIR",
        "COMSPEC",
        "PATHEXT",
        "USERPROFILE",
        "USERNAME",
        "HOMEDRIVE",
        "HOMEPATH",
        "APPDATA",
        "LOCALAPPDATA",
        "PROGRAMDATA",
        "PROGRAMFILES",
        "PROGRAMFILES(X86)",
    };

    /// <summary>Runs in the main process: whether the <c>BrowserWindow</c> that shows a DevTools target is visible and not minimized. Upstream's function in <c>windowVisible</c>.</summary>
    private const string WindowVisibleScript = """
        ({ BrowserWindow, webContents }, targetId) => {
          const contents = webContents.fromDevToolsTargetId(targetId);
          if (contents === undefined) return false;
          const window = BrowserWindow.fromWebContents(contents);
          return window !== null && window.isVisible() && !window.isMinimized();
        }
        """;

    /// <summary>Runs in the main process: the title of the <c>BrowserWindow</c> that shows a DevTools target, undefined for a view. Upstream's <c>osWindowTitle</c>.</summary>
    private const string OsWindowTitle = """
        ({ BrowserWindow, webContents }, targetId) => {
          const contents = webContents.fromDevToolsTargetId(targetId);
          if (contents === undefined) return undefined;
          const window = BrowserWindow.fromWebContents(contents);
          return window instanceof BrowserWindow && window.webContents.id === contents.id ? window.getTitle() : undefined;
        }
        """;

    /// <summary>
    /// Runs in the main process: the media source id of the <c>BrowserWindow</c> whose own page a DevTools target is
    /// (<c>window:&lt;id&gt;:0</c>), undefined for a view. <c>fromWebContents</c> also answers the window a <c>WebContentsView</c> sits
    /// in, where an OS key goes to whichever page has focus, not to the view. Upstream's <c>mediaSourceId</c>.
    /// </summary>
    private const string MediaSourceId = """
        ({ BrowserWindow, webContents }, targetId) => {
          const contents = webContents.fromDevToolsTargetId(targetId);
          if (contents === undefined) return undefined;
          const window = BrowserWindow.fromWebContents(contents);
          return window?.webContents.id === contents.id ? window.getMediaSourceId() : undefined;
        }
        """;

    /// <summary>Closes the web contents of a target past any <c>beforeunload</c> guard. Upstream's function in <c>closeWindow</c>.</summary>
    private const string CloseContents = """
        async ({ webContents }, { targetId, webview }) => {
          const contents = webContents.fromDevToolsTargetId(targetId);
          if (contents === undefined || contents.isDestroyed()) return webview;
          const destroyed = new Promise((resolve) => contents.once('destroyed', () => resolve()));
          contents.close({ waitForBeforeUnload: false });
          if (webview) await destroyed;
          return true;
        }
        """;

    /// <summary>Runs in the main process: reloads the web contents of a target. Upstream's function in <c>reloadGuest</c>.</summary>
    private const string ReloadContents = """
        ({ webContents }, targetId) => webContents.fromDevToolsTargetId(targetId)?.reload()
        """;

    /// <summary>Runs in the main process: the web contents id of a target. Upstream's function in <c>webviewFocus</c>.</summary>
    private const string ContentsIdOf = """
        ({ webContents }, targetId) => webContents.fromDevToolsTargetId(targetId)?.id
        """;

    /// <summary>Upstream's <c>WEBVIEW_KEYS_LOST</c>.</summary>
    private const string WebviewKeysLost =
        "the focused element of this screen is a <webview>, and it did not take the keys; type through the screen of its guest from context.waitForScreen()";

    /// <summary>
    /// Runs in the page: focuses the <c>&lt;webview&gt;</c> element that holds focus again, when one does; answers whether it holds focus.
    /// Upstream's <c>REFOCUS_WEBVIEW</c>.
    /// </summary>
    private const string RefocusWebview = """
        () => {
          const closed = globalThis[Symbol.for('e2e.closedShadowRoots')];
          const focused = () => {
            let active = document.activeElement;
            while (active !== null && active.localName !== 'webview') {
              const inner = (active.shadowRoot ?? closed?.get(active) ?? null)?.activeElement ?? null;
              if (inner === null) break;
              active = inner;
            }
            return active;
          };
          const webview = focused();
          if (webview?.localName !== 'webview' || !(webview instanceof HTMLElement)) return true;
          webview.blur();
          webview.focus();
          return focused() === webview;
        }
        """;

    /// <summary>
    /// Runs in the page that holds a guest: focuses the one <c>&lt;webview&gt;</c> element that shows it, found by its web contents id, or by
    /// its address in an app with no inspector; answers whether it holds focus. Upstream's <c>FOCUS_WEBVIEW</c>.
    /// </summary>
    private const string FocusWebview = """
        ({ contentsId, url }) => {
          const closed = globalThis[Symbol.for('e2e.closedShadowRoots')];
          const shadowOf = (element) => element.shadowRoot ?? closed?.get(element) ?? null;
          const webviews = [];
          const visit = (root) => {
            for (const element of root.querySelectorAll('*')) {
              if (element.localName === 'webview' && element instanceof HTMLElement) webviews.push(element);
              const shadow = shadowOf(element);
              if (shadow !== null) visit(shadow);
            }
          };
          visit(document);
          const shows = (webview) => {
            try {
              return contentsId === null ? webview.getURL() === url : webview.getWebContentsId() === contentsId;
            } catch {
              return false;
            }
          };
          const matches = webviews.filter(shows);
          const webview = matches.length === 1 ? matches[0] : undefined;
          if (webview === undefined) return false;
          const focused = () => {
            let active = document.activeElement;
            while (active !== null && active.localName !== 'webview') {
              const inner = shadowOf(active)?.activeElement ?? null;
              if (inner === null) break;
              active = inner;
            }
            return active;
          };
          const before = focused();
          if (before !== webview && before instanceof HTMLElement) before.blur();
          webview.focus();
          return focused() === webview;
        }
        """;

    /// <summary>Keeps a <c>beforeunload</c> guard from holding the app's quit. Upstream's function in <c>quitGracefully</c>.</summary>
    private const string PreventUnloadGuards = """
        ({ webContents }) => {
          for (const contents of webContents.getAllWebContents()) contents.on('will-prevent-unload', (event) => event.preventDefault());
        }
        """;

    /// <summary>Tracks a quit until exit, or until the app or one of its windows vetoes it. Upstream's <c>watchQuit</c>.</summary>
    private const string WatchQuit = """
        ({ app, BrowserWindow }, binding) => {
          const quitting = Symbol.for('e2e.quitting');
          const state = globalThis;
          const report = Reflect.get(globalThis, binding);
          const set = (value) => {
            if (state[quitting] === value) return;
            state[quitting] = value;
            if (report) report(String(value));
          };
          state[quitting] = false;
          const veto = (event) => {
            // Later listeners can prevent the same event.
            queueMicrotask(() => { if (event.defaultPrevented) set(false); });
          };
          app.prependListener('before-quit', (event) => {
            set(true);
            veto(event);
          });
          app.on('will-quit', veto);
          app.on('quit', () => set(true));
          const watch = (window) => {
            window.on('close', veto);
            window.webContents.on('will-prevent-unload', (event) => {
              // For beforeunload, preventing the event lets the window close.
              queueMicrotask(() => { if (!event.defaultPrevented) set(false); });
            });
          };
          for (const window of BrowserWindow.getAllWindows()) watch(window);
          app.on('browser-window-created', (_event, window) => watch(window));
        }
        """;

    /// <summary>Runs in a window: settles once its deferred and module scripts have run. Upstream's <c>scriptsRan</c>.</summary>
    private const string ScriptsRan = """
        () => {
          const [entry] = performance.getEntriesByType('navigation');
          if (document.readyState === 'complete' || (entry instanceof PerformanceNavigationTiming && entry.domContentLoadedEventEnd > 0)) return undefined;
          return new Promise((resolve) => addEventListener('DOMContentLoaded', () => setTimeout(resolve, 0), { once: true }));
        }
        """;

    /// <summary>
    /// Runs in the main process: writes the sessions' storage and cookies to disk, then ends the app with <c>app.exit(0)</c>, which no window
    /// or quit handler can veto. Upstream's function in <c>flushAndExit</c>.
    /// </summary>
    private const string FlushAndExit = """
        async ({ app: electronApp, session, webContents }, flushMs) => {
          const sessions = new Set([session.defaultSession, ...webContents.getAllWebContents().map((contents) => contents.session)]);
          const flushed = Promise.all([...sessions].map(async (each) => {
            each.flushStorageData();
            await each.cookies.flushStore();
          }));
          await Promise.race([flushed, new Promise((resolve) => setTimeout(resolve, flushMs))]);
          electronApp.exit(0);
        }
        """;

    /// <summary>Upstream's function in <c>keepWindowsDrawing</c>.</summary>
    private const string KeepDrawing = """
        ({ app: electronApp, webContents }) => {
          for (const contents of webContents.getAllWebContents()) contents.setBackgroundThrottling(false);
          electronApp.on('browser-window-created', (_event, window) => window.webContents.setBackgroundThrottling(false));
        }
        """;

    /// <summary>Upstream's function in <c>placeDownloads</c>.</summary>
    private const string PlaceDownloads = """
        ({ app: electronApp, session, webContents }, { downloads, saved: earlier }) => {
          electronApp.setPath('downloads', downloads);
          // Compared without case: two names that differ only in case are one file on macOS and Windows.
          const taken = new Set(earlier.map((name) => name.toLowerCase()));
          // A file the app wrote there itself since launch is taken too; an Electron before getBuiltinModule knows only the list.
          const files = process.getBuiltinModule?.('node:fs');
          // A file's folder, its separators either way round: an app on Windows may write either.
          const folderOf = (file) => file.replace(/[\\/][^\\/]*$/, '').replaceAll('\\', '/').toLowerCase();
          const unique = (name) => {
            const dot = name.lastIndexOf('.');
            const [stem, extension] = dot > 0 && new TextEncoder().encode(name.slice(dot)).length < 240 ? [name.slice(0, dot), name.slice(dot)] : [name, ''];
            // A name longer than a file system takes is cut at whole characters, its extension kept.
            const fit = (tail) => {
              const characters = Array.from(stem);
              while (characters.length > 1 && new TextEncoder().encode(characters.join('') + tail).length > 255) characters.pop();
              return characters.join('') + tail;
            };
            let candidate = fit(extension);
            for (let count = 1; taken.has(candidate.toLowerCase()) || files?.existsSync(`${downloads}/${candidate}`) === true; count += 1) candidate = fit(` (${count})${extension}`);
            taken.add(candidate.toLowerCase());
            return candidate;
          };
          // A session's path is read when it starts, which may be before this runs: each download is placed explicitly, in
          // the sessions there are (a partition the app's ready handler made, too) and in every one made later.
          const placed = new Set();
          const place = (target) => {
            if (placed.has(target)) return;
            placed.add(target);
            target.on('will-download', (_event, item) => {
              const chosen = item.getSavePath();
              if (chosen === '') item.setSavePath(`${downloads}/${unique(item.getFilename())}`);
              // A path the app chose in the downloads folder is taken, so a later download is not given it.
              else if (folderOf(chosen) === folderOf(`${downloads}/-`)) taken.add((chosen.split(/[\\/]/).pop() ?? '').toLowerCase());
              // What `context.waitForDownload` reads: each download the app started, and how it ended.
              // One the app cancelled in its own listener before this one gets no `done`.
              const entry = { filename: item.getFilename(), path: item.getSavePath(), state: item.getState() === 'cancelled' ? 'cancelled' : 'progressing' };
              const log = (globalThis.e2eDownloads ??= []);
              log.push(entry);
              item.on('updated', () => {
                const state = item.getState();
                if (state === 'progressing' || state === 'interrupted') entry.state = state;
              });
              item.once('done', (_done, state) => {
                entry.path = item.getSavePath();
                entry.state = state;
              });
            });
          };
          place(session.defaultSession);
          for (const contents of webContents.getAllWebContents()) place(contents.session);
          electronApp.on('session-created', place);
          // A session the app made before this ran, with no window on it yet, is placed when a window first uses it.
          electronApp.on('web-contents-created', (_event, contents) => place(contents.session));
        }
        """;
}

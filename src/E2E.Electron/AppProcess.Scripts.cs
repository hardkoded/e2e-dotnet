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
          return contents === undefined ? undefined : BrowserWindow.fromWebContents(contents)?.getTitle();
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
        ({ webContents }, targetId) => {
          const contents = webContents.fromDevToolsTargetId(targetId);
          if (contents === undefined || contents.isDestroyed()) return false;
          contents.close({ waitForBeforeUnload: false });
          return true;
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
            const [stem, extension] = dot > 0 ? [name.slice(0, dot), name.slice(dot)] : [name, ''];
            let candidate = name;
            for (let count = 1; taken.has(candidate.toLowerCase()) || files?.existsSync(`${downloads}/${candidate}`) === true; count += 1) candidate = `${stem} (${count})${extension}`;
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
              const entry = { filename: item.getFilename(), path: item.getSavePath(), state: 'progressing' };
              const log = (globalThis.e2eDownloads ??= []);
              log.push(entry);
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

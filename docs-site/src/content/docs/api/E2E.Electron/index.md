---
title: "E2E.Electron"
description: "The Electron engine: an Electron app's windows and captures, driven with trusted input through the DevTools protocol."
editUrl: false
sidebar:
  label: "E2E.Electron"
---

[API reference](/api/)

The Electron engine: an Electron app's windows and captures, driven with trusted input through the DevTools protocol.

## Classes

| Type | Summary |
| --- | --- |
| [AppDownload](/api/E2E.Electron/AppDownload/) | A download the app started: the name the server or the link gave it, where it is saved, and Electron's state for it. Upstream's AppDownload. |
| [AppWindow](/api/E2E.Electron/AppWindow/) | One open window of the app: its page and the serial its node ids carry. Upstream's AppWindow. |
| [Budget](/api/E2E.Electron/Budget/) | One operation's budget, as core's CallBudget keeps it, with this engine's failure translation. Port of upstream's Budget in budget.ts. |
| [Budgets](/api/E2E.Electron/Budgets/) | The free functions of budget.ts (withBudget, answerWithin). .NET-only holder name: C# has no free functions. |
| [CallWindow](/api/E2E.Electron/CallWindow/) | Where a call goes among the app's windows: the shown one for a call that names no screen, else the one its screen names. CallWindow.None is an app with no open window, which leaves no first one to have closed: the next to open is both. CallWindow.Closed is a window a call names that is no longer open, which no other stands in for. What either fails with is the caller's to say. Upstream's CallWindow. |
| [CallWindow.Closed](/api/E2E.Electron/CallWindow.Closed/) | The window the call names is no longer open. |
| [CallWindow.Found](/api/E2E.Electron/CallWindow.Found/) | The open window the call goes to. |
| [CallWindow.None](/api/E2E.Electron/CallWindow.None/) | The app has no open window. |
| [CheckedLaunchOptions](/api/E2E.Electron/CheckedLaunchOptions/) | What app.open() was given, checked. Upstream's return shape of checkLaunchOptions. |
| [ConsoleTexts](/api/E2E.Electron/ConsoleTexts/) | The text of a console call, and where it was made, and an exception nothing caught as a pageError entry, from what the DevTools protocol reports them with. Port of upstream's console-text.ts. .NET-only holder name: C# has no free functions. An argument is a protocol Runtime.RemoteObject as JSON. |
| [Dialog](/api/E2E.Electron/Dialog/) | An alert or confirm as a test's handler sees it. Upstream's Dialog. |
| [DialogHandler](/api/E2E.Electron/DialogHandler/) | What answers a dialog: Accept, Dismiss, or a function that must call AcceptAsync() or DismissAsync() before it returns. Upstream's DialogHandler. |
| [ElectronAppOpenOptions](/api/E2E.Electron/ElectronAppOpenOptions/) | What App.OpenAsync(options) takes on an Electron target: arguments and variables of the test's own over the target's for one launch. A running app refuses them without Restart. The next launch uses the target's defaults. Upstream's ElectronAppOpenOptions. |
| [ElectronContext](/api/E2E.Electron/ElectronContext/) | The context of an Electron target: the app, each of its windows as a screen, and what the app does, flat on it: context.EvaluateAsync(), context.Expect. The window calls are left out, since ScreensAsync and WaitForScreenAsync replace them, and so is Locator: screen.Locator() queries one window. Each call is a context.&lt;method&gt; step. Upstream's ElectronContext (electron/fixtures.ts). |
| [ElectronDownload](/api/E2E.Electron/ElectronDownload/) | A download the app finished: the file the app saved itself, which the test reads. The result of WaitForDownloadAsync. |
| [ElectronEngine](/api/E2E.Electron/ElectronEngine/) | The Electron engine for e2e: an Electron app's body built with the public DefineEngine(EngineSpec), validated by the same rules and graded by the same capabilities as any other engine. Core imports nothing from here, and this package imports nothing from another engine and no automation library: it speaks the DevTools protocol itself. Port of upstream's engine.ts (electron() and ElectronEngine) and engine-entry.ts. .NET-only holder name: C# has no free functions, and a method cannot take the name of its namespace. |
| [ElectronEngineAdapter](/api/E2E.Electron/ElectronEngineAdapter/) | .NET-only (removed with IEngine, #2341 and #2790): the Electron engine as the in-tree IEngine contract the test base classes (ElectronTest) run, over the same ElectronSurface that Create(ElectronOptions) hands to the handle. Upstream has the handle only: its harness calls the surface's methods and the electron fixture factory itself. It contributes the Electron fixture the way the web engine contributes Browser. A test launches the app with app.open(), on an empty user-data directory of its attempt's own; app.restart() relaunches it on the same data, context.storage.clear() quits it and empties the data, leaving it closed until the next app.open(), and every test ends with the app quit. Its windows are the tabs the agent and a window's ActivateAsync(CancellationToken) switch between. The session each attempt gets is ElectronSession. |
| [ElectronExecutable](/api/E2E.Electron/ElectronExecutable/) | Which executable a launch starts: the one electron({ executablePath }) names, else the Electron binary of the electron package installed in the project. Port of upstream's executable.ts. .NET-only holder name: C# has no free functions. |
| [ElectronExpectOptions](/api/E2E.Electron/ElectronExpectOptions/) | The options of an expect(electron) matcher: how long it polls. Upstream's inline { timeout } option bag. |
| [ElectronFixtures](/api/E2E.Electron/ElectronFixtures/) | What a session on an ElectronEngineAdapter holds beside Screen and App: nothing of its own, since the app's members are flat on ElectronContext. Upstream's ElectronFixtures. |
| [ElectronKeyboard](/api/E2E.Electron/ElectronKeyboard/) | Keyboard input to the active window, for whatever holds focus there. Upstream's ElectronKeyboard. |
| [ElectronLaunchOptions](/api/E2E.Electron/ElectronLaunchOptions/) | What context.launch adds to the target's own launch arguments and the engine's env. Upstream's ElectronLaunchOptions. |
| [ElectronMenu](/api/E2E.Electron/ElectronMenu/) | The app's menu bar, read and pressed through macOS accessibility with the menus closed, so nothing opens on screen and the app can stay in the background. macOS only, with Accessibility permission. Upstream's ElectronMenu (fixtures.ts); its electron.ts builds the handle. |
| [ElectronMenuItem](/api/E2E.Electron/ElectronMenuItem/) | One item of the app's menu bar, as ItemsAsync(CancellationToken) reads it. Upstream's ElectronMenuItem in fixtures.ts. A Shortcut or Submenu the item does not have is null, as upstream leaves the property out. |
| [ElectronMetadata](/api/E2E.Electron/ElectronMetadata/) | What Metadata names about the app an Electron context runs: the versions the app's last launch reported, else the installed binary's. Upstream's ElectronMetadata (electron/fixtures.ts). |
| [ElectronMouse](/api/E2E.Electron/ElectronMouse/) | Pointer input to the active window, in viewport CSS pixels. Upstream's ElectronMouse. |
| [ElectronOptions](/api/E2E.Electron/ElectronOptions/) | Options of the Electron engine: what the engine is given. The app under test is the target's app (appPath, launchArguments); these options only say how the engine starts Electron and reads its windows. Port of upstream's ElectronOptions in options.ts. |
| [ElectronOptionsResolver](/api/E2E.Electron/ElectronOptionsResolver/) | .NET-only holder name (C# has no free functions): the functions and constants of upstream's options.ts. |
| [ElectronProcess](/api/E2E.Electron/ElectronProcess/) | Starts the Electron binary and holds its process: the DevTools pipe to its windows, the address of its main process's inspector once it prints one, what it wrote to stderr, and the kill that takes its whole process tree. Port of upstream's launcher.ts (ElectronProcess and its free functions, here static members). The DevTools pipe is Unix-only for now: a .NET process cannot pass the two extra descriptors Chromium reads, so the start goes through sh, which maps the child's stdin and stdout to fd 3 and 4. |
| [ElectronScreenMembers](/api/E2E.Electron/ElectronScreenMembers/) | What this engine adds to each screen of a context: the window's own URL, a CSS locator in it, code run in its page, and its reload. The harness makes one per screen, over a context whose operations name that window. Upstream's ElectronScreenMembers (screen-members.ts), whose createScreenMembers is Create. Upstream's harness copies these onto the core screen; C# objects take no members at run time, so a test reads them as screen.Members&lt;ElectronScreenMembers&gt;() (Members&lt;T&gt;). |
| [ElectronSession](/api/E2E.Electron/ElectronSession/) | One attempt's session with the Electron app, exposed to the runner as the contract's session. .NET-only adapter: upstream's engine hands the harness the ElectronSurface's methods through defineEngine (observe, locate, perform, keyboard, session.restart, artifacts.screenshot), and the port's IEngineSession is that same set as one object. It holds no state of its own: every call goes to its ElectronSurface. |
| [ElectronUrlExpectOptions](/api/E2E.Electron/ElectronUrlExpectOptions/) | The options of toHaveURL. Upstream's inline { ignoreCase, timeout } option bag. |
| [Evaluate](/api/E2E.Electron/Evaluate/) | Test code run inside the app, in its main process or in a window's page: the function sent as source text, its argument as a protocol value, and what it returns brought back as plain data. Port of upstream's evaluate.ts. .NET-only holder name: C# has no free functions. Not ported: functionSource, which prints a JavaScript function's source; a .NET caller passes the source text itself. |
| [EvaluateException](/api/E2E.Electron/EvaluateException/) | What a function run in the app threw: its own failure, not the engine's. Upstream's EvaluateError. |
| [ExecutableDescription](/api/E2E.Electron/ExecutableDescription/) | What DescribeExecutable says: pass, warn or fail, and why. |
| [FinishedDownload](/api/E2E.Electron/FinishedDownload/) | A download context.waitForDownload saw finish. Upstream's FinishedDownload. |
| [LaunchCommand](/api/E2E.Electron/LaunchCommand/) | What a launch starts. Upstream's LaunchCommand in launcher.ts. |
| [LaunchExtra](/api/E2E.Electron/LaunchExtra/) | The arguments and variables one launch adds to the target's own. Upstream's LaunchExtra. |
| [LaunchSetup](/api/E2E.Electron/LaunchSetup/) | What a launch reads from the run and the attempt. Upstream's LaunchSetup. |
| [MainProcess](/api/E2E.Electron/MainProcess/) | The app's main process, reached over the Node inspector it opens with --inspect: where context.evaluate runs, and where the main process's console is read. An app that opens no inspector has none of this. Port of upstream's main-process.ts. |
| [PageTarget](/api/E2E.Electron/PageTarget/) | One page target of the app: a window's or a view's web contents, its DevTools session, the isolated world the engine's page-side code runs in, and its keyboard, mouse, and touchscreen. Port of upstream's page.ts. |
| [ProcessExit](/api/E2E.Electron/ProcessExit/) | How the app's process ended. Upstream's ProcessExit. .NET-only: Signal is always null, because .NET reports a process killed by a signal as the exit code 128 + signal. |
| [ResolvedElectronOptions](/api/E2E.Electron/ResolvedElectronOptions/) | The options with defaults applied, checked once at config load. Port of upstream's ResolvedElectronOptions. |
| [Windows](/api/E2E.Electron/Windows/) | The running app's windows: the registry of the pages it opened, which one is shown (the one a call that names no window goes to, as the agent's do), which one is first (the one a test's screen stays on), and the node refs that name a node in one. Port of upstream's windows.ts. The registry is read by operations and written by page events from other threads, so each member holds a lock; upstream runs on one thread. |

## Interfaces

| Type | Summary |
| --- | --- |
| [IElectronExpectation](/api/E2E.Electron/IElectronExpectation/) | What expect(electron) asserts of the active window, each polled until the assertion timeout or Timeout. Upstream's ElectronExpectation in fixtures.ts; the C# name takes the interface prefix. |

## Enums

| Type | Summary |
| --- | --- |
| [DialogType](/api/E2E.Electron/DialogType/) | The kind of an Electron dialog. Electron has no prompt. Upstream's Dialog['type']. |
| [PageEvent](/api/E2E.Electron/PageEvent/) | The events of a PageTarget. Upstream's PageEvent. |
| [TouchEmulationScope](/api/E2E.Electron/TouchEmulationScope/) | Where touchscreen emulation failed: the window's own session, or a frame of another site. Upstream's 'window' \| 'frame'. |

## Delegates

| Type | Summary |
| --- | --- |
| [MainConsole](/api/E2E.Electron/MainConsole/) | One line the main process wrote to its console, and where in its code. Upstream's MainConsole. |
| [WindowTitle](/api/E2E.Electron/WindowTitle/) | Reads the OS window's title of a window's page; null for a view with no window of its own. Upstream's WindowTitle. |

# Windows app tests

Windows desktop apps run on `WinAppEngine` (project `E2E.WinApp`). The engine drives the app through Windows UI Automation, with the library behind the `winapp ui` command of the [Windows App CLI](https://learn.microsoft.com/windows/apps/dev-tools/winapp-cli/ui-automation). It runs on Windows only, and needs no other tool installed. WinUI 3, WPF, WinForms, and Win32 apps all expose UI Automation.

`DesktopEngine` (`E2E.Desktop`, upstream's desktop engine) also drives Windows apps from code, with `DesktopTest`: see [On Windows](macos.md#on-windows). The `e2e` tool uses `WinAppEngine` for a `windows` target.

## Contents

- The fixture
- A test
- Window controls
- Screens
- The agent's tools
- `e2e explore` and `e2e mcp`
- Requirements
- Known limits

## The fixture

Install `E2E.WinApp.NUnit` (or `E2E.WinApp.XUnit.V3` or `E2E.WinApp.TUnit`) and derive from its `WinAppTest`. With TUnit, write `[Test]` methods as with NUnit, and mark the class `[NotInParallel]` so one window is in the foreground at a time. The app comes from `e2e.config.json`. The `agents`, `cache`, and timeout settings come from the same file.

```json
{
  "targets": [
    {
      "platform": "windows",
      "app": {
        "appPath": "../MyApp/bin/x64/Debug/net10.0-windows10.0.22621.0/MyApp.exe",
        "bundleId": "MyApp"
      }
    }
  ]
}
```

```csharp
using E2E.WinApp.NUnit;

public sealed class SettingsTests : WinAppTest
{
    [Test]
    public async Task Shows_the_settings_page() =>
        await Expect.That(Screen.GetByRole("button", new() { Name = "Save" })).ToBeVisibleAsync();
}
```

With TUnit, import `E2E.WinApp.TUnit`, use TUnit's `[Test]`, and mark the class `[NotInParallel]`:

```csharp
using E2E;
using E2E.WinApp.TUnit;

[NotInParallel]
public sealed class SettingsTests : WinAppTest
{
    [Test]
    public async Task Shows_the_settings_page() =>
        await Expect.That(Screen.GetByRole("button", new() { Name = "Save" })).ToBeVisibleAsync();
}
```

- A `windows` target takes `app.appPath` and `app.bundleId`, not `app.url`. `appPath` is the executable to launch, relative to the folder of `e2e.config.json`. `bundleId` is the app's process name: with `appPath` it is the name the agent's `open_app` tool knows the app by; alone, the engine attaches to the running app of that name and never ends it. `app.launchArguments` (an array of strings) are the arguments of every fresh launch; a Windows app has no `app.permissions`. `identity` and `environment` key the replay cache (topic `setup`).
- `WinAppTest` launches the app fresh before each test and ends it after when the target names `app.appPath`; a target with `app.bundleId` alone attaches to the running app and leaves it running, so tests share its state, gives the agent `WinAppTools`, and sets the step timeout to 90 seconds. A desktop app has no URL, so `App.OpenAsync()` takes no path: it relaunches the app, and `WinAppTest` already does that before each test. `App.RestartAsync()` relaunches it too; the engine does not know where the app keeps its data, so a test that needs clean data removes it before the launch.
- To set a value in code, override `AppId` or `AppPath`. Override `CreateWinAppOptions()` to change the `WinAppOptions`: `LaunchArguments`, `LaunchTimeout`, `Settle` (the wait after an injected input, 150 ms by default; `Settle = false` skips it), and `PhysicalInput` (the real pointer and keyboard, off by default; see the actions below).
- `Window` is the window fixture of the test's session: open and close the app, resize and maximize its window, answer a dialog.
- `E2E_WINAPP_APP_PATH` names the executable over the config, so one config serves a build in another place.
- The base class adds no `[Category]`. Tag your tests, for example `[assembly: Category("Windows")]`, so a run on another host can skip them.

## A test

`Screen` finds controls by test id, which is the control's `AutomationId` (`AutomationProperties.AutomationId` in XAML, `.AutomationId(...)` in Microsoft.UI.Reactor), by role, by name, and by text. The roles follow the browser vocabulary: a `Button` is `button`, a `ToggleSwitch` is `switch`, an `Edit` is `textbox`, a `PasswordBox` or a Win32 or Windows Forms password edit is a secure `textbox`, a `ListView` is `list` with `listitem`s, a `ComboBox` is `combobox`, a `ContentDialog`, flyout, or popup is `dialog`, and the app's window is `window`. A control type the map does not name keeps its UI Automation type, lower-cased, as its role.

```csharp
[Test]
public async Task The_agent_signs_in()
{
    await Agent.ActAsync("sign in as {user}", new ActOptions { Params = new() { ["user"] = Credentials.User("benchmark") } });
    await Expect.That(Screen.GetByTestId("success-message")).ToBeVisibleAsync();
}
```

The benchmark app (`apps/WinAppBenchmark`) has tests for every locator verb. This is an excerpt of `LoginFormTests.cs`.

```csharp
    [Test]
    public async Task Signs_in_and_logs_out()
    {
        await Screen.GetByTestId("email-input").FillAsync(_account.Username);
        await Screen.GetByTestId("password-input").FillAsync(_account.Password);
        await Screen.GetByTestId("login-button").TapAsync();
        await Expect.That(Screen.GetByTestId("success-message")).ToHaveTextAsync("Logged in successfully");
        // ...
    }
```

Every action goes through the control's own UI Automation pattern when it has one. By default the app stays in the background: it is launched without being brought forward, a control that is a window of its own (Win32, Windows Forms) is focused in place, and keys are posted to the control that holds the window's focus. A WinUI or WPF control has no window of its own and takes no posted key, so drive such an app with `PhysicalInput = true` in `WinAppOptions` (override `CreateWinAppOptions`). With it, keys and the pointer go through `SendInput` into the window brought forward:

Known limit, as upstream: if the app has never activated its window (a fresh launch in the background), the first focus or fill of a control that is a window of its own, or the first secondary tap, makes that window the app's active window, and Windows raises it above the window in front. It can also take the foreground, and the keyboard with it. Do not rely on the window staying behind for that first action.

| Action | What the engine does |
| --- | --- |
| `TapAsync` | The control's pattern: invoke, select, toggle, or expand. A text field without one is focused. Any other control without one gets a click on its middle with `PhysicalInput`, and is `UNSUPPORTED_CAPABILITY` without it. |
| `DoubleTapAsync`, `HoverAsync`, a long press, a drag | The real pointer on the control's middle. `PhysicalInput` only: without it they are not offered and fail with `UNSUPPORTED_CAPABILITY`. |
| `SecondaryTapAsync` | A right click on the control's middle with `PhysicalInput`. Without it, the context menu asked of the control's own window (`WM_CONTEXTMENU`); a control with none is `UNSUPPORTED_CAPABILITY`. |
| `FillAsync`, `ClearAsync` | A Win32 or Windows Forms edit takes the text as its own message (`WM_SETTEXT`), which leaves the caret at the start; any other field the value pattern. A control that refuses it (a `RichEditBox`) gets focus, then `Ctrl+A` and the text typed with `PhysicalInput`, or its text selected (`EM_SETSEL`) and the text posted without it. |
| `PressAsync` | Focus, then the key: `Enter`, `Escape`, `Tab`, arrows, `F1` to `F12`, `Control+`, `Shift+`, `Alt+`, `Meta+` (the Windows key) and `ControlOrMeta+` (Control). One character is typed as itself. A combo with a modifier, other than `Shift` with a letter, needs `PhysicalInput = true` in `WinAppOptions` (override `CreateWinAppOptions`). Without it the combo fails with `UNSUPPORTED_CAPABILITY` and sends nothing. |
| `PressSequentiallyAsync` | Focus, then the text typed. |
| `SelectOptionAsync` | Expands a combo box, reads the options, and selects the one with that name, value, or automation id. A list, tab list, or radio group is read as it is. |
| `CheckAsync`, `UncheckAsync` | The toggle pattern. A radio button is selected; it cannot be unchecked. Nothing is sent when the state already matches. |
| `FocusAsync` | A control that is a window of its own takes focus in place; any other through UI Automation's focus. |
| `ScrollIntoViewAsync` | The scroll-item pattern. |
| `SwipeAsync` on a node | With `PhysicalInput`, up and down turn the mouse wheel over the control, a few notches at a time. Left and right use its scroll pattern, as does any swipe without `PhysicalInput` or when the desktop cannot take input; the pattern steps by a share of the whole extent. On the screen, the largest scrollable control is swiped the same way, else, with `PhysicalInput`, the mouse wheel turns over the window for up and down. A swipe of the screen with no scrollable control is `NOT_ACTIONABLE`, except up or down with `PhysicalInput`. |
| `ToHaveScreenshotAsync` | A capture of the main window with every secure field painted black. |

The session also offers `HoverAsync`, `LongPressAsync`, `DragToAsync`, `SecondaryTapAsync` (a right click), and `TypeTextAsync` on `WindowSession`, which `Window.Session` returns (`WinAppTest.Session` is the same session).

## Window controls

`Window` is a fixture, not an agent tool. A test calls it to arrange or assert window state. Every method takes an optional `CancellationToken`.

| Member | What it does |
| --- | --- |
| `OpenAppAsync(app?, options?)` | Brings an app forward. Without a name, the app under test. `new OpenAppOptions { Relaunch = true }` ends it first; `LaunchArguments` apply to that launch alone. Another name is a running app, found by process name, window title, or process id. |
| `CloseAppAsync()` | Ends the app the session started, so the next `OpenAppAsync` launches it fresh. An attached app is left running. |
| `ForegroundAppAsync()` | The app's name and the title of its main window, as `ForegroundApp(Name, BundleId)`. |
| `ListWindowsAsync()` | The app's visible top-level windows, with titles and boxes. |
| `ResizeAsync(width, height)` | Resizes the main window to a logical size. The next observation reads the new layout. |
| `MaximizeAsync()`, `RestoreAsync()`, `MinimizeAsync()` | The window state. Keys and clicks need the window restored. |
| `AlertAsync(AlertAction.Accept \| Dismiss)` | Answers the open dialog, as the last observation saw it: accept presses its primary button (a `ContentDialog`'s `PrimaryButton`, else a button named OK, Yes, Confirm, Accept, Save, or Continue), dismiss presses its close or secondary button, else sends Escape. A dialog's listed buttons can be tapped by id too, and that tap replays from the trace cache. |

## Screens

Every visible top-level window of the app is a screen of the test context: `context.Screens()` lists them (the first window first, the rest in the order they opened; the id is the window handle), and a screen can be activated or closed. A call that names a screen reads and acts in that window alone, with no popup window merged in, and does not make it active; keys go to that window. A call that names none keeps the merged view: the active window, then the popups of the app. Activating a screen reads and acts in it from then on, until it closes. A screen that closed fails the call with `NOT_ACTIONABLE`, never another window in its place. The app opens its own windows, so there is no `Open`.

A test closes the app and opens it again, and the app starts from its home list. This is an excerpt of `DeviceFixtureTests.cs`.

```csharp
    [Test]
    public async Task CloseApp_then_openApp_relaunches_on_the_home_list()
    {
        await Window.CloseAppAsync();
        await Window.OpenAppAsync();
        Assert.That((await Window.ForegroundAppAsync()).Name, Is.EqualTo(AppName));
        // ...
    }
```

## The agent's tools

`WinAppTools.Create(engine)` is what `WinAppTest` hands the agent (`AgentTools`). Each tool is scoped to the `windows` platform.

- `open_app`: opens an app by name, with `relaunch` to restart the app under test fresh.
- `alert`: accepts or dismisses the open dialog.

Both are mutating, so the trace cache records them as replay gaps. The agent's tap, type, scroll, and screenshot are the engine's own actions and need no tool.

## `e2e explore` and `e2e mcp`

Both read the target's platform. A `windows` target launches the executable `app.appPath` names (or attaches to the running app `app.bundleId` names) before the first observation, the way a test does, and has no `navigate` tool. Run them on Windows, from the folder of `e2e.config.json`:

```bash
e2e explore "open the login form and sign in"
e2e mcp
```

On another host a `windows` target is `INVALID_CONFIG` before any session opens. A library caller of `Explore.ExploreAsync` with a `windows` target sets `ExploreOptions.EngineDefinition` to the `Engine<WinAppWorkerData>` that `WinAppEngine.Create` returns, or puts it on the target with `E2EConfig.WithTarget`.

## Requirements

- Windows 10 or 11, .NET 10. The library is `Microsoft.Windows.SDK.BuildTools.WinApp.UIAutomation`, which the package brings; `winapp.exe` is not needed. The library ships Windows assets only, so a test project on plain `net10.0` adds `<AssetTargetFallback>$(AssetTargetFallback);net10.0-windows7.0</AssetTargetFallback>` and `NU1701` to `NoWarn` (or targets `net10.0-windows`); without it restore fails with `NU1202`.
- A desktop session for the app's window. Pattern actions (invoke, set value, toggle, select) and posted keys work with the window anywhere. With `PhysicalInput`, keys, clicks, drags, and the wheel go through `SendInput`, which reaches the window in the foreground only, so a locked screen, a disconnected remote desktop, or a CI runner without an unlocked desktop fails those with `NOT_ACTIONABLE`.
- WinUI 3 controls are windowless and take no posted key, so a WinUI app needs `PhysicalInput`; a `RichEditBox` takes no value pattern and is filled through the keyboard.
- The app is a process the engine can start: an unpackaged build (`WindowsPackageType None`) launches from its executable. A packaged (MSIX) app starts through a broker and exits at once, so name its process in `app.bundleId` and start it yourself, or launch it from the test with `Window.OpenAppAsync(name)`.

## Known limits

- `Screen.BackAsync` is `UNSUPPORTED_CAPABILITY`: a desktop app has no history the engine can see. Tap the app's own back button.
- `Context.Storage.ClearAsync` is `UNSUPPORTED_CAPABILITY`: the engine does not know where the app keeps its data.
- No video: `video` on a `windows` target fails the attempt with `UNSUPPORTED_CAPABILITY`.
- No tap modifiers: a pattern invoke holds no keys.
- A screenshot is the main window only. A flyout, menu, or combo box list that WinUI opens in its own popup window is in the observation, not in the image. Secure fields in the main window are covered; a secure field without a box withholds the image.
- `Selected` is read for radio buttons, tabs, list items, data items, and tree items (their selection item pattern) and for nothing else; a radio button that is selected is also checked.
- The agent's `open_app` opens apps, not URLs. There is no deep-link tool.
- The app's console output reaches the attempt's app log; a WinUI app writes little there.

A control in a window that a Win32, Windows Forms, or WPF modal dialog has disabled reads as disabled. Any node action on it but a hover, a scroll, or a focus waits for the dialog to close within the action's timeout, then fails with `ACTION_FAILED` (engine code `NOT_ACTIONABLE`) and the reason `the window is disabled, as it is while a dialog is open over it`. A box that already shows the state `CheckAsync` or `UncheckAsync` asks for is left alone, with no wait. The dialog itself is in the observation, nested in the window it disabled and enabled, so `Screen.GetByRole("dialog", "Confirm").GetByRole("button", "OK")` reaches its button. A key with no node (`PressAsync`) goes to the active window and waits the same way, within the operation's timeout (5 s when it names none), for that window to take input, then fails with `NOT_ACTIONABLE` ("a dialog keeps the window disabled past the timeout"); activate the dialog first to send it a key.

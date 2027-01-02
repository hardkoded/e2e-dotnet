# macOS desktop app tests

This topic covers macOS; the same engine on Windows is in [On Windows](#on-windows).

Native macOS apps run on `DesktopEngine` (project `E2E.Desktop`), the port of upstream's `@e2e-dev/desktop`. The engine reads and drives the app through the macOS Accessibility tree, with a managed driver over the system frameworks that runs in the test process. Tests use the same `Screen`, `Expect`, and agent APIs as web tests. **Desktop support is experimental.** The `DesktopOptions`, the `DesktopContextMembers`, and how the engine behaves can change in any release, including a patch, until it's stable. Pin the `E2E.Desktop` package to an exact version, with no floating version, and read the release notes before you upgrade. The engine runs on macOS 13 or later, and on Windows 10 or later on x64; its platform is the OS it runs on. A config with a desktop target still loads on Linux, and its other targets run there when you pick them with `Target`. A run that includes the desktop target on Linux stops with `UNSUPPORTED_CAPABILITY` before any test starts.

## Contents

- Set up
- Point at your app
- A test
- The desktop context
- What differs from the web
- Options
- `e2e explore` and `e2e mcp`
- On Windows

## Set up

Install `E2E.Desktop.NUnit` (or `E2E.Desktop.XUnit.V3` or `E2E.Desktop.TUnit`). On a Mac, the app that starts the tests needs two permissions in **System Settings > Privacy & Security**: your terminal, IDE, or CI agent needs **Accessibility**, to read and drive the app, and **Screen Recording**, for screenshots. `e2e doctor` checks the driver, both permissions, and the `appPath` build.

## Point at your app

```json
{
  "targets": [
    {
      "name": "mac",
      "platform": "macos",
      "app": { "appPath": "build/MyApp.app", "launchArguments": { "AppleLanguages": ["fr"] } }
    }
  ]
}
```

`app.appPath` is a built `.app` bundle, or `app.bundleId` an installed app's bundle id or name, such as `com.apple.calculator`. With both, the `appPath` build is launched, and its `CFBundleIdentifier` must be `bundleId`. `e2e doctor` and the start of a run refuse an `appPath` bundle whose executable is missing (a build cut short) or lost its execute permission, naming the file. `app.launchArguments` go to every launch. An object entry becomes `-name value`, as on iOS (`LaunchArgumentValues` in code), so `{ "AppleLanguages": ["fr"] }` opens the app in French. The launched app gets only a minimal environment (`HOME`, `USER`, `LOGNAME`, `SHELL`, `PATH`, `TMPDIR`, `LANG`, `LC_*`, `__CF_USER_TEXT_ENCODING`), so secrets, model keys, and CI tokens never leak into it (plus `E2E_DESKTOP_LAUNCH`, the launch token the engine tracks the process by; an app that hides its environment, such as a built-in one, an App Store app, or a build signed with `restrict`, gets `-E2EDesktopLaunch=<token>` as its last argument). `app.url` and `app.permissions` are refused.

## A test

Derive from `DesktopTest`. By default `App.OpenAsync()` leaves the app in the background; it leaves a running app alone, and `App.OpenAsync(new AppOpenOptions { Restart = true })` relaunches it. A test launches the app itself, and every test ends with the app quit. Run with `--headed` for apps that need to come forward before they show a window. Override `CreateDesktopOptions()` to return `new DesktopOptions { PhysicalInput = true }` to bring the app forward too and turn on physical input.

```csharp
using E2E.Desktop.NUnit;

public sealed class SignInTests : DesktopTest
{
    [Test]
    public async Task Signs_in()
    {
        await App.OpenAsync();
        await Screen.GetByRole("textbox", new() { Name = "Username" }).FillAsync("ada");
        await Screen.GetByRole("button", new() { Name = "Sign in" }).TapAsync();
        await Expect.That(Screen.GetByTestId("status")).ToContainTextAsync("Signed in as ada");
    }
}
```

Roles use the names the web uses: `textbox`, `checkbox`, `combobox`, `button`. Static text is `text`, which is not a `GetByRole` role: find it with `GetByText`. A toolbar search field with no room to show collapses into a `button`, named by macOS (`Search` in English): tap it to open the `textbox`. A control's name is the one macOS accessibility gives it: its title, or its accessibility label. On the desktop engine `GetByText` matches the text a node shows, and its name only when it shows none (a field has no text of its own, so it answers by its name). A row, cell, table, list, group, pane, or window reads the text shown inside it as its text to `ToHaveTextAsync`, `ToContainTextAsync`, and `TextContentAsync()`: static text, headings, and text field values, not password fields or hidden nodes (a row that is itself hidden keeps them). A screen swipe and `ScrollUntilVisibleAsync` scroll the innermost pane under the window's center. `GetByPlaceholder` is not supported: find a field with no label with `GetByRole("textbox", name)`. `GetByTestId` finds the control's `AXIdentifier`.

## The desktop context

`DesktopTest` gives `WindowContext` (upstream's `DesktopContext`): the app, with every window it has open as a screen. The engine adds no members to it. Open and quit the app with `App.OpenAsync()` and `App.CloseAsync()`, and send keys with `Screen.Keyboard`. `context.Metadata` is a `DesktopMetadata` with `DriverVersion`.

| Method | What it does |
| --- | --- |
| `ScreensAsync(matcher)` | The app's open windows. While a window is recorded or shared, macOS 27 puts a Window sharing button, and a small window of its own, in its title bar: neither is read, and the window isn't listed |
| `WaitForScreenAsync(trigger, options)` | Runs `trigger` and returns the window it opens, without making it active |
| `WaitForScreenAsync(new ScreenMatcher { Title = ... }, options)` | Waits for a window by title and returns it, without making it active |
| `Screen.Keyboard.PressAsync(key)` | Presses a key or a combo such as `ControlOrMeta+2` into the app's first window, for an app with no control that takes keyboard focus |
| `Screen.Keyboard.TypeAsync(text)` | Types text into the focused field |
| `App.CloseAsync()` | Quits the app. `App.OpenAsync()` launches it again |

### Work with several windows

Each window is a screen of the test's context. `Screen` is the app's first window for the whole test, with its sheets and open menus. If the first window disappears from the list while another stays open, a call that names the first screen fails with `ACTION_FAILED`; it works again when the same window returns, and a new window with the same title doesn't take its place. `WindowContext.WaitForScreenAsync()` runs the step that opens another window and returns it as a screen of its own:

```csharp
var context = (WindowContext)Context.Context!;
var settings = await context.WaitForScreenAsync(() =>
    Screen.GetByRole("button", new() { Name = "Settings…" }).TapAsync());
await Expect.That(settings.GetByRole("checkbox", new() { Name = "Launch at login" })).ToBeVisibleAsync();
await settings.CloseAsync();
```

A screen has everything `Screen` has, and `TitleAsync()`, `IsClosedAsync()`, `ActivateAsync()`, and `CloseAsync()`. Reads and taps reach it wherever it is. Its `Keyboard` brings the window to the front first, since the OS sends keys to the front window. For a window that is already open, such as a dialog the app showed by itself, pick it with `context.ScreensAsync(new ScreenMatcher { Title = "Settings" })`. The agent acts on one active window instead: the one a test made active with `ActivateAsync()`, else the app's focused window.

## What differs from the web

- **Input.** The app runs in the background. Actions use the Accessibility API and keys go into the app's own event queue, so your mouse and keyboard stay free. `DoubleTap`, `Hover`, taps at a point, and `screen.Members<DesktopScreenMembers>().Mouse` (`MoveAsync`, `DownAsync`, `UpAsync`, for a drag that pauses before release) need `PhysicalInput`, which brings the app forward and uses the real pointer and keyboard. Assert the preview between `DownAsync` and `UpAsync`; a held button is released when the test ends. An action on a disabled control waits within the action's timeout for the app to enable it, then fails with `ACTION_FAILED` (nothing was sent). A click is refused when another window, or a control inside the element, is under the pointer.
- **Keys.** Named keys, letters, digits, and ``, . / ; ' [ ] \ - = ` `` only. A capital letter alone types a capital, as `Shift+a` does. Under `ControlOrMeta`, `Meta`, `Control`, or `Alt` a letter's case does not matter, as on the web: `ControlOrMeta+A` is `ControlOrMeta+a`. Add `Shift` for a shortcut that takes it. System shortcuts such as `ControlOrMeta+q` are refused: use `App.CloseAsync()`. A shortcut's letter is the one on the Mac's keyboard layout; one with a digit or punctuation that the layout types only with Shift (`ControlOrMeta+2` on AZERTY) fails as unsupported. Without `PhysicalInput`, a `ControlOrMeta` shortcut reaches only the app's menu bar. A menu item's shortcut works while the item is enabled. An app in the background disables the items that act on its window's content, such as Bold, Close, and Save, so `PressAsync` fails with `ACTION_FAILED`, names the item, and sends nothing. It reads the menu bar for at most 1 second first, and sends the key when it cannot read it whole in that time, or when it has more menus or items than the check reads. Run headed, which brings the app to the front and leaves your pointer free, or use `PhysicalInput`. A shortcut that the focused control or the key window handles, such as a SwiftUI button's `.keyboardShortcut`, does nothing, and `PressAsync` still succeeds. Use `PhysicalInput` for those. Select All, Copy, Cut, and Paste (`ControlOrMeta+a`, `+c`, `+x`, `+v`) work in a focused text field in the background and never touch your clipboard: Copy and Cut keep plain text for the session, and Paste inserts what the session copied last (`type` or `fill` enters other text). Copy and Cut with no text selected, Paste with nothing copied, and all three in a password field fail with `ACTION_FAILED` and send nothing. Where `ControlOrMeta+c` and `ControlOrMeta+x` go to the app as keys, as in a headed session, a press saves your clipboard first, and it goes back when the last session that copied ends, unless you copied something since (a copy you make within a second after the shortcut is replaced; see the desktop reference's Clipboard section); Copy and Cut menu items, context menus, and buttons that copy still replace it. A locator's `PressAsync` needs a control that takes keyboard focus; for an app with none, use `Screen.Keyboard.PressAsync()`.
- **Select.** `SelectOptionAsync` matches by option label, not index. A table row's label is all the text it shows, and a label two rows show is refused. On a tab view the options are its tabs only, not the controls or text on the open tab's page. A disabled option fails with `ACTION_FAILED` naming it, and the menu closes. For an editable combo box, use `FillAsync`.
- **Windows.** `Screen` reads the app's first window for the whole test. The window the agent acts on is the one a test made active with `ActivateAsync()`, else the focused window, else the app's main window, else the first visible window. Sheets and open menus are included; window chrome is excluded. Minimized windows and rows scrolled out of their list read as hidden, so `GetByRole` skips them, while `GetByText` and `GetByTestId` still match them. A row scrolled out of its list is read without its content, so `GetByText`, `GetByTestId`, and a tap or check don't reach text or a control inside it until the row is on screen; use `ScrollUntilVisibleAsync`. A tap, `CheckAsync`, or `UncheckAsync` on a hidden node scrolls it into view first or is refused, and a failure after that scroll is `ACTION_FAILED` as an action that may have taken effect, and never retried, since the list moved. The Siri dialog macOS 27 can put over an app is read only when a test makes it active.
- **One context at a time.** Starting a context while the last one still restores the clipboard or quits its app fails with `UNSUPPORTED_CAPABILITY` ("the last one is still closing"). Wait for the close to finish; the screen is free again once it settles, even when it fails.
- **Reading.** A read that finds the screen locked fails at once with `ENGINE_FAILURE`. A window deeper than `MaxDepth`, or one with more than the 8,000 elements a read takes, makes locators keep retrying until timeout, and refuses screenshots of that window. Before `App.OpenAsync()`, or after `App.CloseAsync()`, a locator fails at once with `APP_NOT_OPEN`.
- **Menu bar.** On macOS, every read of the screen includes the app's status items (what it puts at the right of the menu bar): the last child of the window's root is a `menubar` of one `menuitem` per item, and an app with no window reads as that `menubar` alone. An item is named by its title, else its image's description, else its tooltip. `TapAsync` opens its menu, and closes an open one; an item with no menu gets a press, which runs its action, such as showing a popover. An open menu's items and a popover's controls are read under the item, a closed menu's are not, and a submenu's once its parent item is tapped. A tap on a menu item picks it and closes the menu. These nodes are in no window: `PressAsync`, key-by-key typing, `HoverAsync`, and `DoubleTapAsync` fail on them, `FillAsync` works, and a screenshot shows none of them and fails for an app with no window. An app with no Dock icon is open once its status items can be read, with no window; one with a Dock icon still waits for its window. A checkmark on a menu item is not read as `checked`. On Windows, notification area icons are not read.
- **Not supported.** The app's own menus (File, Edit), web content (use `WebEngineAdapter`), `Context.Storage.ClearAsync`, `Screen.BackAsync`, video, tap modifiers, `GetByPlaceholder`, `ToBeInViewportAsync`, `BlurAsync`, `LongPressAsync`, `DragToAsync`, `SetInputFilesAsync`, and `SelectOptionAsync` by index. One worker per target.
- **Choices the tree does not mark.** Some apps draw which option is chosen but do not tell the tree. In System Settings > Displays, the resolution options are buttons, and none shows `[selected]`, `[checked]`, or a value; `ToBeCheckedAsync` fails on them. Do not take the option marked Default as the one in use. Take a screenshot: the chosen option is highlighted, and the options are in the same order as their buttons in the tree. Choices that tell the tree, such as Light, Dark, and Auto in Appearance, show `[selected]`.
- **Secrets.** A password field never exposes its value. A screenshot shows the window as drawn: nothing is painted over.

## Options

| `DesktopOptions` | Type | Default |
| --- | --- | --- |
| `Snapshot` | `DesktopSnapshotMode` (`Full` or `Interactive`) | `Full` |
| `PhysicalInput` | `bool` | `false` |
| `Settle` and `SettleMilliseconds` | `bool`, `int` | `true`, `150` |
| `MaxDepth` | `int`, 1 to 50 | `24` |
| `Attach` | `bool` | `false` |

`Interactive` makes the agent's observations read only controls; locators and `Expect` read the whole window either way. `SettleMilliseconds` is how long the engine waits after an agent action before the agent reads the screen. `MaxDepth` is how many levels of a window a read goes down: raise it when locators on a deeply nested app time out on a read only in part.

`Attach` works on macOS in a session or a test run: `App.OpenAsync()` attaches to the copy of the app the user already runs, with their documents and accounts, in front when several run (`INVALID_STATE` when none is). Closing the session leaves that copy open, and `CloseAppAsync()` refuses to quit it (`UNSUPPORTED_CAPABILITY`). A copy with no window open, such as Finder, gets the reopen event a Dock click sends, in the background, while it is the only copy of its app that runs, and the session opens on the window it shows; a copy that opens none (a menu bar app) opens with no window, on its status items alone. `App.OpenAsync()` fails with `ENGINE_FAILURE` on a locked screen or a copy whose window stays unreadable for 10 s. With no copy running, the engine launches one and quits it as usual. A fresh launch of an app that always runs, such as Finder, is refused by macOS (`Launchd job spawn failed`) and fails with `ENGINE_FAILURE`, naming the running copy: attach to it. A running copy cannot take the target's `launchArguments`, so that case is `INVALID_STATE`. A test that attaches reads and changes the user's own copy and its data, so keep it out of CI and out of suites that expect a fresh app. Open one with `open_session {engine: {package: "@e2e-dev/desktop", options: {platform: "macos", attach: true}}, app: {bundleId: "..."}}`.

## `e2e explore` and `e2e mcp`

A `macos` target works in `e2e explore` and `e2e mcp` on a Mac. The agent launches the app with `App.OpenAsync()` before its first observation, as a test does.

## On Windows

`DesktopTest` and `DesktopEngine.Create` also drive Windows apps, through UI Automation. A `DesktopTest` target is `{ "platform": "windows", "app": { "appPath": "build/MyApp.exe" } }`. `e2e doctor`, `e2e explore`, and `e2e mcp` (with `@e2e-dev/desktop` too) build `WinAppEngine` for a `windows` target instead, see [windows.md](windows.md). Windows asks for no permission, but needs a signed-in desktop session.

- **App.** `app.appPath` is an `.exe`; `app.bundleId` an executable's name, with or without `.exe` (`mspaint`), found through the registry's App Paths, then `PATH`. With both, `bundleId` must name the `appPath` file. `app.launchArguments` is a list only. The app gets only system variables of the run's environment (`SystemRoot`, `PATH`, `TEMP`, `USERPROFILE`, `APPDATA`, and the like). No `Attach`.
- **Input.** The app stays in the background, but some actions can bring it forward (WPF, WinUI, .NET 8 Windows Forms, an app run as administrator). A control a modal dialog disabled reads as disabled, and an action on it (not a hover or scroll) waits for the dialog to close, then fails with `ACTION_FAILED`.
- **Keys.** `ControlOrMeta` is Control, `Meta` the Windows key, and `Insert` is pressable. Without `PhysicalInput`, a shortcut with a modifier (other than `Shift` with a letter) fails with `UNSUPPORTED_CAPABILITY`. Every `Meta` shortcut, `Alt+F4`, `Alt+Tab`, `Alt+Escape`, `Control+Alt+Delete`, and `Control+Shift+Escape` are refused. Copy and Cut replace the clipboard.
- **Roles and ids.** Roles come from the UI Automation control type (Edit is `textbox`, List item `option`, a picking List `listbox`). `GetByTestId` finds the `AutomationId` (a control's `Name` in Windows Forms).
- **Select.** On a combo box, editable or not, `SelectOptionAsync` selects a matching preset and never writes free text; use `FillAsync` for a value the list does not have. A missing option fails with `ACTION_FAILED`, listing up to 20 available names when the control exposes them.
- **Windows.** A window on another virtual desktop is not listed. Notification area icons are not read.

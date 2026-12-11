# Windows

The engine (`WinAppEngine`, built into the `E2E.Cli` tool) runs on Windows
10 or 11 only. There is no engine to install. The app stays in the
background, and the user's mouse and keyboard stay free, unless you pass
`physicalInput` in `open_session`:
`{engine: {package: "@e2e-dev/desktop", options: {platform: "windows", physicalInput: true}}, app: {...}}`.

## Name the app

- `appPath`: the executable to launch fresh, such as `build/MyApp.exe`,
  absolute or relative to the server's working directory. The session quits
  the app it launched at `close_session`.
- `bundleId`: the app's process name. Alone, it attaches to the running app
  of that name (the user starts it first) and leaves it running at
  `close_session`, so tests and sessions share its state. With `appPath` it
  is the name the app is known by.

```text
open_session {engine: {package: "@e2e-dev/desktop", options: {platform: "windows"}}, app: {appPath: "build/MyApp.exe"}}
open_session {engine: {package: "@e2e-dev/desktop", options: {platform: "windows"}}, app: {bundleId: "MyApp"}}
```

## Set up

Windows asks for no permission. The server must run in a signed-in desktop
session, not as a service. With `physicalInput`, a locked screen, a
disconnected remote desktop, or a session with no desktop fails key and
click actions with `NOT_ACTIONABLE`.

## Which apps work

- Win32, Windows Forms, WPF, and WinUI apps expose UI Automation, which is
  what the engine reads and drives. Content an app draws itself is not in
  the tree, as everywhere.
- An unpackaged build launches from its executable. A packaged (MSIX) app
  starts through a broker and exits at once, so the engine cannot launch
  it: start it yourself and name its process in `bundleId`, which attaches
  to the running app.
- There is no `attach` option on Windows: `attach: true` is a macOS desktop
  engine option, and naming it with platform `windows` fails with
  `INVALID_CONFIG`. To work in the user's own copy, name the app by
  `bundleId` alone, as above.
- The session cannot pass launch arguments to a copy it attaches to; it
  launches fresh only from `appPath`, with `app.launchArguments` when given.

## Limits

- Actions through a control's UI Automation pattern (tap to invoke, select,
  or toggle; `type` through the value pattern) work with the window
  anywhere, in the background. Keys are posted to the app's window, which
  a Win32 or Windows Forms app handles in the background. A WinUI or WPF
  control has no window of its own and takes no posted key: reopen with
  `physicalInput` (telling the user first) to type into one.
- A double click, a hover, a drag, and a click on a control with no
  pattern need the real pointer: without `physicalInput` they fail with
  `UNSUPPORTED_CAPABILITY`. With it they go through `SendInput` into the
  window brought forward.
- A shortcut with a modifier (`ControlOrMeta+s`, `Alt+f`) needs the real
  keyboard: without `physicalInput` it fails with `UNSUPPORTED_CAPABILITY`
  and sends nothing. `ControlOrMeta` is Control and `Meta` the Windows
  key. `Shift` with a letter types the capital letter.
- Do not press a shortcut that quits the app, locks the session, or opens
  Task Manager: `close_session` ends an app the session launched.
- A screenshot is the main window only; a flyout, menu, or combo box list
  in its own popup window is in the observation, not in the image. Secure
  fields are painted black in it.
- A long list is read item by item, off-screen rows too, and its line
  carries no `more out of view` count. A window with a very long list can
  then be read only in part, and a locator in it keeps failing until the
  list is shorter: filter it with the app's search field. Sorting only
  moves the rows you want into the part that is read.

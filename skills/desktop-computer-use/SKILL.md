---
name: desktop-computer-use
description: Operates native desktop apps on this computer for the user through the e2e MCP server, with no e2e project or config. Opens an app, reads its controls as text from the accessibility tree, clicks, types, and presses keys, and reads results back, without screenshots and, in most apps, with the user's mouse and keyboard left free. Use when asked to open, use, or control a desktop app (a calculator, a notes or settings app, a native app the user built), to do a task in one, or to read something from one. Not for web pages in a browser, or for content an app draws on a canvas, such as a spreadsheet grid.
---

# Use desktop apps with e2e

The e2e MCP server drives a native app on this computer through the OS
accessibility tree (UI Automation on Windows), with the desktop engine
(`@e2e-dev/desktop`, with `options.platform` `macos` or `windows`). The
screen comes back as text, one line per control with an id, and an action
goes to a control, not to a point on the screen. No screenshot is needed to
find a button, and in most apps the session runs in the background, so the
user's pointer and keyboard stay free. The OS reference names the apps that
come to the front.

You need no e2e project and no config: `open_session` names the engine and
the app.

## When to use it

Use it for a task in a native desktop app on this computer: compute
something in a calculator, change a setting, read a value from an app, fill
in a form in an app the user built.

Do not use it for:

- A web page or web app. Open it in a browser session instead:
  `open_session {engine: "@e2e-dev/web", app: {url: "https://example.com"}}`.
- An Electron app (Slack, VS Code, Discord) or another app that draws its
  window as web content. The tree shows little or nothing of it, and this
  skill does not cover it yet.
- Content an app draws itself: a spreadsheet's cell grid, a design or
  drawing canvas, a map, a game. The tree does not list it, and typing into
  it is refused. Say so to the user, and use the app's own scripting
  interface if the user agrees to it.
- An OS the engine does not support. Only the OSes in
  [OS references](#os-references) work; on any other, opening the session
  fails.
- Writing a test of a desktop app. That is the `e2e-dotnet` skill's job.

## Set up

1. **The server.** Look for `open_session` among your tools
   (`mcp__e2e__open_session` in Claude Code). It comes from the `E2E.Cli`
   tool, which also carries the desktop engines, so there is no engine to
   install per directory: if `e2e` is not on the PATH, install it with
   `dotnet tool install --global E2E.Cli`. Without the server, ask the user
   before you change their config, then register it for every directory,
   since there is no project:

   ```bash
   claude mcp add --scope user e2e -- e2e mcp
   ```

   Codex reads `[mcp_servers.e2e]` with `command = "e2e"` and
   `args = ["mcp"]` from `~/.codex/config.toml`. The tools load in a new
   session.
2. **The OS.** Read the reference for this OS for its permissions and
   limits. When `open_session` fails with `ENGINE_FAILURE`, its message
   names what is missing. In an e2e project whose config has a desktop
   target, `e2e doctor` checks the same things; it needs a config, so in a
   directory without one, the `open_session` error is the check.

## Open the app

```text
open_session {engine: {package: "@e2e-dev/desktop", options: {platform: "macos"}}, app: {bundleId: "<app>"}}
```

On Windows the platform is `windows`. How to name `<app>` (`bundleId` or
`appPath`) depends on the OS: see its reference.

- The session launches a fresh copy of the app and quits it at
  `close_session`. A copy the user already has open is left alone, unless
  the OS reference lists `attach` (macOS), or, on Windows, the app is named
  by `bundleId` alone.
- The app stays in the background. Pass `headed: true` when the user wants
  to watch or keep the app, when opening fails because the app opened no
  window in the background, or when you will edit a document: format text,
  save, or close it. An app may turn off those commands while it is in the
  background. On macOS `headed` brings the app to the front; the user's
  pointer stays free; tell the user that their typing goes to that app
  while it is in front.
- To pass engine options, write `engine` as an object, as above.
  `physicalInput` brings the app forward and moves the user's real pointer
  and keyboard: use it only for what fails without it, and tell the user
  first. On Windows, a shortcut, a double click, a hover, a drag, and any
  key into a WinUI or WPF app need `physicalInput`.

## Work in the app

1. `call {tool: "observe"}` lists the window, one control per line:
   `#n14 button "4" testid="Four"`. Names follow the user's language; a
   `testid` does not, so prefer it in code (with `locate`, as
   `call {tool: "locate", args: {testId: "Four"}}`). On a large screen,
   hidden nodes and long runs of like nodes, such as the rows of a list,
   are counted on one line each, and `observe` again shows the same. Find
   them with `locate` instead, which lists the matches it finds, such as
   `call {tool: "locate", args: {role: "row"}}`.
2. Act one control at a time through `call`; each action reports what
   changed on the screen. There is no `run_code` tool in this port, so
   there is no string of steps to run at once: `type` (which sets a field's
   text as written), `tap`, `press`, and `locate` are separate calls:

   ```text
   call {tool: "type", args: {target: "n40", text: "quarterly report"}}
   call {tool: "tap", args: {target: "n41"}}
   call {tool: "locate", args: {role: "row"}}
   ```

3. Press keys by their portable names: `ControlOrMeta+a`, never `Cmd` or
   `Ctrl`. `Meta` is the OS key. Shortcuts that quit, lock, or log out are
   refused on macOS (the reference lists them); `close_session` ends the
   app.
4. The app's menu bar may not be in the tree, so you cannot tap a menu
   item. Press the item's key shortcut instead, such as `ControlOrMeta+n`
   for a new document. The OS reference says which shortcuts reach the app.
5. Typing with no target goes to the focused field: tap the field first.
   Text typed key by key passes through the app's autocorrect, which can
   change it; `type` with a target sets the text as written. Read it back
   either way.
6. A long list or table, such as every process or every file in a big
   folder, can show only the rows on screen, and its line then counts the
   rest: `#n3 table (1125 more out of view)`. Never rank or count the rows
   of one screen as if they were the whole list. Sort the list by its column
   header, or narrow it with the app's search field or a filter, then read
   the rows on screen, and scroll for more. A snapshot reads at most a few
   thousand controls, so a window can still be read only in part: the
   observation then ends with a line that starts `[observation truncated`,
   and a locator can fail saying the window was read only in part. Never
   count, rank, or search the rows of a partial read.
7. Take a `screenshot` only for what the tree does not show, such as a chart
   or a picture.
8. Report what you read from the app, not what you expected it to show.

## Finish

Call `close_session` when the task is done, and give the user the result in
your reply: closing quits the app the session launched. Keep a session open
only when the user asks to keep the app open, and open that session with
`headed: true` so its window is in front: an app in the background shows the
user nothing. An open session closes, and quits the app it launched, after
30 idle minutes, after 4 hours in all, or when your client exits: tell the
user so. (A copy the session attached to, or on Windows an app named by
`bundleId` alone, is left running instead; the OS reference says which.)

## When it fails

| Error | What to do |
| --- | --- |
| `ENGINE_FAILURE` at open | The message names the cause: a missing permission, no app by that name, or no window. Fix it as the OS reference says. |
| `INVALID_ARGUMENT`: a config file exists | The server runs in an e2e project, where `engine` is refused. Open a desktop target of that config if it has one; otherwise tell the user the server must start outside the project. |
| `ACTION_FAILED`: no field has keyboard focus | Tap the field, then type. |
| `ACTION_FAILED`: a menu item is disabled while the app is in the background | Nothing was sent. Ask the user to bring the app's window to the front, then press again. Close and reopen with `headed: true` (or, on macOS, with `physicalInput: true`, telling the user first) only when nothing in the app would be lost: closing quits the app. |
| `UNSUPPORTED_CAPABILITY` | The engine cannot do that on this OS, or not without `physicalInput`. The message and the OS reference name another way. |

## OS references

Read the one for the OS you run on. Each says how to name an app, what to
set up, and what does not work.

| OS | Read |
| --- | --- |
| macOS | [references/macos.md](references/macos.md) |
| Windows | [references/windows.md](references/windows.md) |

# Driving the app over MCP

`e2e mcp` serves an e2e project to a coding agent over MCP (stdio). The
coding agent will drive the app the way the testing agent does, write a test
as it walks the flow, and check its locators before writing them.
Running tests and reading a failed run stay with `dotnet test`.

**In the .NET port** a session drives one target of `e2e.config.json`: the one `open_session` names with `target`, or the one `e2e mcp --target` names, or the only one the config declares (several without a name is `TARGET_REQUIRED`). A
`web` target runs in a Chromium browser. An `ios` or `android` target with
`app.bundleId` or `app.appPath` runs on a local simulator or emulator through
`MobileEngine`: it needs Node 22.12 or newer and a booted device, and
`E2E_MOBILE_DEVICE` names one. With `E2E_MOBILE_PROVIDER=limrun` the session
leases a hosted Limrun device instead (set `LIMRUN_API_KEY`); with
`E2E_MOBILE_PROVIDER=devflow` it attaches to the MAUI app you launched (see
[mobile.md](mobile.md)). `open_session` leases the device, and the lease bills
until `close_session` releases it: close sessions you no longer need. The idle
timeout, the four-hour limit, and a server shutdown release it too, within the
config's `cleanupTimeout`. A release that fails or outlives that budget is reported
as a `Cleanup:` line in the result, and the device may stay leased and billed until
the provider's own time limit ends the lease. A device
session has no `navigate` tool. A `windows` target with `app.appPath` (the executable to
launch) or `app.bundleId` (the process name of a running app) runs on
`WinAppEngine` through Windows UI Automation, on Windows only, and needs an
unlocked desktop for keys and clicks (see [windows.md](windows.md)); it launches
the app before the first observation and has no `navigate` tool either. The catalog is the testing agent's own actions plus `locate`,
`test_lines`, and `screenshot`. `start_recording` and `stop_recording` join them when the engine records video. Not ported: the project's own tools,
and the tap, hover, and type at a point. `e2e init --yes` registers the
server in `.mcp.json`, `.cursor/mcp.json`, and `.codex/config.toml` (Codex); to do it yourself, see below.

## Contents

- Setup
- Tools
- The catalog
- Workflow
- Rules

## Setup

The server ships with the `E2E.Cli` tool (`dotnet tool install --global E2E.Cli`).
Register it with the client:

```bash
claude mcp add e2e -- e2e mcp   # Claude Code
```

Or declare it in the client's project config (`.mcp.json` for Claude Code,
`.cursor/mcp.json` for Cursor, `.vscode/mcp.json` for VS Code):

```json
{ "mcpServers": { "e2e": { "command": "e2e", "args": ["mcp"] } } }
```

Codex reads `.codex/config.toml` in a trusted project:

```toml
[mcp_servers.e2e]
command = "e2e"
args = ["mcp"]
```

Start a new Codex session from the project directory after the tool is installed. To add Codex to an existing setup, run `e2e init --yes --skills none --mcp .codex/config.toml`. Re-running `init` keeps the comments and the other settings of the file and repairs only `command` and `args`.

OpenCode takes another shape, in the project's `opencode.json`. Write the
file; `opencode mcp add e2e -- <command>` writes the global config instead.
`e2e init` does not write it.

```json
{ "mcp": { "e2e": { "type": "local", "command": ["e2e", "mcp"] } } }
```

In a clone of the e2e-dotnet repo, run it as
`dotnet run --project src/E2E.Cli -- mcp`.

Sessions run on the project's config (`e2e.config.json`): in a project
without one, plain `open_session` fails with `CONFIG_NOT_FOUND`; name the
engine instead: `open_session {engine: "@e2e-dev/web", app: {url: "http://localhost:3000"}}`,
or `{engine: {package: "@e2e-dev/mobile", options: {platform: "ios"}}, app: {bundleId: "<app>"}}`.
The port has no package loader, so `engine` names one of its built-in
engines: `@e2e-dev/web`, `@e2e-dev/mobile` (`options.platform` `ios` or
`android`), or `@e2e-dev/desktop` (`options.platform` `windows` or `macos`);
any other package, export, or option is `INVALID_ARGUMENT`. `app` takes any
key of a config target's `app`. That session has no credentials, secrets, or
project tools, and `engine` excludes `target`, `config`, and `test`; where a
config file exists, `engine` is refused. `dotnet test` and
`open_session {test}` still need a config, so set the project up before
writing tests (topic `setup`). `open_session {config}` and `--config` take an
absolute path or one relative to the server's working directory (`cwd` in the
client's MCP config); a missing file fails `CONFIG_NOT_FOUND` naming the
resolved path and that directory.

Flags: `--config <path>` names the default config file, `--target <name>`
fixes the target every session opens on, `--headed` shows the browser in
sessions that do not set `headed` (sessions are headless by default),
`--max-sessions <n>` sets how many sessions may be open at once (default 4,
1 through 16). A bad value exits with code 2. The server exits with 0 when
the client disconnects or on Ctrl+C or `SIGTERM`, and with 1 on an
unexpected error. Stdout carries only the protocol; diagnostics go to
stderr. What user code prints (a test the server runs through `open_session {test}`) goes to stderr too,
with every configured secret value replaced by its `<secret:name>` marker, even split across writes.
Output printed while a config loads is held until its secrets are known; if the load fails it is
withheld and a `[warning] withheld N bytes` line takes its place.
An error nobody caught is logged redacted; one that ends the process exits with 1. A child process that inherits
the server's stdio writes past the redaction.

## Tools

Four tools, all on the server registered as `e2e`; everything a session can
do is a catalog behind `call`. Clients show them with the server name, such
as `mcp__e2e__open_session` in Claude Code; when another MCP server offers a
tool with the same name, use the `e2e` server's.

| Tool | Does |
| --- | --- |
| `open_session` | Loads the config (`config` names another file; default the nearest `e2e.config.json`), boots the browser or device, opens the app (its URL, or launches a device's pinned app; it installs no build, so a local device needs `app.bundleId`), and returns the session id, the catalog, and one line that names the first screen (its revision, path, and node count) without listing it: `observe` lists the nodes, and action results report changes against that screen. Its summary above that line tells the agent to read the `writing-tests` guide (`e2e://guide/writing-tests`) before it writes or edits a test; the server's instructions say the same. Its summary names the app URL, a port assigned for `:0`, and the app command's readiness URL and `env` names; e2e starts nothing else, so a database the app uses runs outside it. The config reads the MCP server's environment, not your shell's. `target` must name the config's target when given. `path` (`"/settings/members"`) opens that page of the app URL instead of its root, and `test_lines` then starts with `await App.OpenAsync("/settings/members");`; pass it whenever you know the page. It is refused with `test` (`INVALID_ARGUMENT`: the test leaves the session where it stopped), on a target with no `app.url`, and on an engine that has no `navigate`. `headed: true` shows the browser when the user wants to watch. `test` (`Namespace.Class.Method`) runs that one NUnit test of the config's `testAssembly` first, as `dotnet test` would (set-up, body, tear-down of the test's own hooks, replay cache as configured), and hands the session over on the screen where it passed or failed. A test marked as expected to fail, with NUnit's property `E2E.Fail` (`[Property("E2E.Fail", "reason")]`, or set in the body), reads `failed as expected` when its body fails, and `UNEXPECTED_PASS` when it passes; the mark does not change `dotnet test`'s verdict: the opening text leads with the outcome and how long it took, then for a failure the error code and message (`HOOK_FAILED in beforeAll: beforeAll failed: ...` when a `[OneTimeSetUp]` failed, so no test ran and the session opens on no screen, `No screen to show: ...`; `TEST_TIMEOUT: test timed out after N ms in phase body` when the test ran out of time; the task's own error when a task the test left faulted unobserved fails during the test, `UNHANDLED_REJECTION` at `close_session` when it faults after the body, and as a stderr warning when it faults after the session closed; `Also failed:` lines for the later ones), the test line it came from with the code around it, the URL, the nodes on screen nearest what a failed locator asked for, and the last steps. `test` must name exactly one test: a name that selects several fails `TEST_AMBIGUOUS` (the message lists them), and a test that starts from a saved session (`[E2ESession]`) fails `SESSION_TEST_UNSUPPORTED`; run it with `dotnet test`. Tests take turns in one server: a second `open_session {test}` waits until the test before it has ended, and a cancel while it waits runs none of its test. `test_lines` then returns only the lines after the test stopped. To fix a failing test, open it this way, look at the screen, and put the lines you ran in the test; close the session, rebuild the test project (restart the server for the new build), and open it again. Build the test project first. The test's own steps print no test line. |
| `tools` | The catalog: one line per tool with its argument names (`?` marks optional), the first sentence of its description, and `[read-only]` where it changes nothing. `tools {tool}` shows the full description and the JSON Schema of its arguments. |
| `call` | Runs one catalog tool: `call {tool: "tap", args: {target: "n42"}}`, where `n42` is the node id that starts a line of the newest observation (`#n42 button "Save"`). Arguments are checked against the tool's schema first; a wrong type, or an argument a tool that declares arguments does not declare, fails with `INVALID_ARGUMENT` naming the field. `back` and `dismiss_keyboard` take no arguments: they drop any they are given and run. |
| `close_session` | Ends the session, disposes the browser or device engine, and releases a hosted device the session leased, each within the config's `cleanupTimeout`. A cleanup that fails or times out is a `Cleanup:` line in the result, with the error's code when it has one (`CLEANUP_TIMEOUT` for a release that outlived the budget). The session frees its slot once its own cleanup finishes, even while an unrelated app is still stopping. With no session open and no `session` argument, it says `No session is open.` |

The server has no tool that runs tests (upstream removed its `run_tests`). Run the suite or a test in your own shell with `dotnet test` (`--filter` picks tests), and, after building the test project and setting `testAssembly`, use `open_session {test}` to stop on the screen where one NUnit test passed or failed.

Every fixed tool takes only the arguments it declares. An unknown one fails
before anything runs, with `Invalid arguments for tool <name>: Unrecognized
key: "<key>"`.

A queued call cancelled by the client does not execute when its turn arrives.

Resources: `e2e://guide` is the skill overview, and `e2e://guide/<topic>`
holds one topic (`e2e guide <topic>` prints the same text). An unknown topic fails with
`UNKNOWN_TOPIC`.

## The catalog

`observe` shows the whole screen, one node per line as `#id role "name" ...`,
under a header with the revision, the path, and the node count (`Current screen
(revision b3, path /, 12 nodes):`). Every action reports what changed since the
last screen: `Screen changes since revision b3 (now revision b4,
12 nodes): 1 added, 1 changed.`, then one line per node, `added`, `changed`
(with `was:` and the line it read before), or `removed`, in document order. A
node id stays the same for as long as its element exists, so a node that is not
listed as removed is still on screen under the id you have. An action that
changes nothing says so (`Screen unchanged since revision b3`, or `No listed
node changed within the wait after this action` when it should have changed
something), focus moving is not a change, and a screen that changed mostly is
sent whole again. `observe` always shows the whole screen and makes it the
screen later changes are measured from. What an engine lacks is missing from its
catalog: `tap` needs the `tap` action kind, `double_tap` `doubleTap`, `type` `fill` (or a keyboard, without a target), `press` `press` (or a keyboard), `select` `selectOption`, `check` and `uncheck` both `check` and `uncheck`, `clear` `clear`, `upload` the `upload` verb (the `EngineCapabilities.Upload` engine), `scroll` and `scroll_to` need scrolling, `back` needs history, `resize_viewport` needs an engine that can resize the viewport,
`long_press`, `right_click`, `hover`, and `drag` need the engine to declare the
action (`longPress`, `secondaryTap`, `hover`, `dragTo`), `tap_at`, `hover_at`, and `drag_at` need the engine to take a bare point or to declare the node verb, `type_at` and `press_at` a `fill` or `press` kind or a keyboard, `select_at` a `selectOption` kind, `screenshot` needs the web engine, and `type_secret` appears only when the
config declares `credentials` or a `secrets` entry.

| Tool | Does |
| --- | --- |
| `observe` | The whole current screen |
| `upload {target, files}` | Attaches project-relative files (or `sample:<name>` files e2e ships) to a file input or an upload control, under the same path policy as the agent's `upload`. Its test line is `SetInputFilesAsync(...)`; a sample file has none. |
| `tap`, `double_tap`, `long_press`, `right_click`, `hover`, `check`, `uncheck`, `clear` `{target}` | Act on one node. `long_press` is for a control with a long-press menu, `right_click` opens a context menu, `hover` shows what the pointer resting on a node reveals. On an engine that declares `TapModifiers` (the web engine), `tap`, `double_tap`, and `right_click` also take an optional `modifiers` list (`Shift`, `Control`, `Alt`, `Meta`, `ControlOrMeta`) to hold keys for the click, as a Shift-click extends a selection |
| `drag {target, to}` | Drag one node and drop it on another, both by node id |
| `type {target, text}` | Replace the text in a field. With a keyboard (the web engine), `target` is optional: without one the text is typed into whatever has focus, and `replace` clears the field first |
| `type_secret {target, name}` | Fill a configured secret by name: a credential's password (`<name>.password`) into a password field, a `secrets` entry into any editable field; you never see the value, and its test line names the credential or secret (`FillAsync(Credentials.User(name).Password)`, `FillAsync(Secrets.Get(name))`) |
| `press {key, target?}` | Press a key on a node, or on whatever has focus |
| `select {target, value}` | Choose an option |
| `scroll {direction, times?, target?}`, `scroll_to {target?, text?, direction?}` | Move the viewport, or page to a node |
| `navigate {url}` | Open a path or an http or https URL. Any other scheme fails with `POLICY_DENIED` |
| `back` | One step back in the history |
| `resize_viewport {width, height}` | Set the viewport size in CSS pixels, 200 to 4096 per side, to check a layout at another width (listed when the engine can resize, as the web engine can). It stays at that size until resized again. It prints no test line: set the size in a test with `Browser.SetViewportAsync` |
| `switch_tab {tab}` | Show another open tab, numbered from 1 in the order the tabs opened (listed when the engine can switch tabs, as the web engine can). A tab the app opens stays in the background until you switch to it. It prints no test line: use `Browser.Tabs()[tab - 1].ActivateAsync()` |
| `close_tab {tab}` | Close an open tab, numbered as `switch_tab` counts them (listed when the engine can close a tab, as the web engine can). The last open tab stays. It prints no test line: use `Browser.Tabs()[tab - 1].CloseAsync()` |
| `dismiss_keyboard` | Hide the on-screen keyboard when it covers what you need to reach (listed when the engine can hide its keyboard, as the mobile engine can). It prints no test line |
| `screenshot {path?}` | The viewport as an image. It masks secure fields only, after a secret fill too. With `path` (a `.png` inside the project, relative to its root, not hidden or under a hidden directory), also saves a full-resolution masked capture there and returns its absolute path; any other path is `POLICY_DENIED` |
| `tap_at {x, y}`, `hover_at {x, y}`, `drag_at {x, y, to_x, to_y}`, `type_at {x, y, value, replace?}`, `press_at {x, y, key}`, `select_at {x, y, value}` | Act at a point of the latest `screenshot`, in that image's pixels, for a target `observe` does not list (a canvas, a map). Before a screenshot they answer with the line that says to take one. Last resort: act on a listed node by id. They print no test line |
| `locate {role? name? text? label? placeholder? testId? exact?}` | Try a locator; see the loop below |
| `start_recording {name?}`, `stop_recording` | Record a video of the app for a person to watch (listed when the engine records video). `name` is up to 64 letters, digits, `-`, and `_`, starting with a letter or digit. One recording at a time; a second start reports the one running. `stop_recording` saves it to `.e2e/videos/<session>/<n>[-<name>].<ext>` under the project root (`-part2`, `-part3` for later pages) and returns each file's absolute path, or the URL a hosted provider keeps it at. `close_session` saves a recording still running. Recordings are not masked, so a secret typed into a plain input shows in the video; a recording stopped after `type_secret` says so |
| `test_lines` | Every test line the session's actions printed, in order, as a draft test body. A fresh session opens it with `await App.OpenAsync();`; after `open_session {test}` it continues the test where it stopped; see below |

A failed action is an error result that starts with the tool, the node, and
the code: `tap n9999 failed: LOCATOR_NOT_FOUND: ...`. It reports the changes
on screen the same way.

### Test lines

Each action answers with the line that repeats it in a test, after the
first line of its result:

```text
tapped button "Sign in"
Test line: await Screen.GetByRole("button", "Sign in").TapAsync();
```

`test_lines` returns every line so far, in order. A fresh session opens the
draft with `await App.OpenAsync();`. Split a new recording into tests, one
behavior each with its checks at the end (topic `writing-tests`,
"Structure"). After `open_session {test}`, the lines start with your next
action and continue the test where it stopped. After an attach to a held test,
the lines belong at the pause point of that test. Paste the lines into a
test, then add the assertions at the end, after every step.

- The locator comes from the node as the newest observation listed it,
  before the action runs. Role and name, label, placeholder, text, and test
  id are tried in that order. The first that matches the node and nothing
  else on the live screen wins, as `locate` would report it.
- A locator that also matches twins is narrowed: to the nodes that render
  (`new RoleOptions { Visible = true }`), then under a container
  (`GetByRole("listitem").Filter("Offer B").GetByRole("button", "Reserve")`),
  then by position (`.Nth(1)`, with a comment saying so). A position is used
  only when the live twins are the ones the observation listed, each in place
  or all moved together.
- At most 10 locators are tried per node.
- Each locator resolves through the engine's `LocateAsync` (2 s each) when
  the engine has one, so the node ids you hold stay valid; otherwise on a
  fresh observation.
- When nothing reaches the node alone, the result says `No test line:` and
  why, and the draft shows the action as a `//` comment. A line that would
  fail is never printed. A failed action prints and records no line.
- A fill names `Credentials.User(name).Username`, `Credentials.User(name).Password`, or `Secrets.Get(name)`, never a value.
- A `navigate` to a URL on the app's origin is written as its path
  (`App.OpenAsync("/settings")`); `back` is `App.BackAsync()`.

| Action | Line |
| --- | --- |
| Opening the session | `App.OpenAsync()` |
| `tap`, `double_tap` | `TapAsync()`, `DoubleTapAsync()` |
| `long_press`, `right_click`, `hover` | `LongPressAsync()`, `SecondaryTapAsync()`, `HoverAsync()` |
| `drag` | `DragToAsync(target)` |
| `type` | `FillAsync(text)`; a credential's username as `FillAsync(Credentials.User(name).Username)` |
| `type_secret` | `FillAsync(Credentials.User(name).Password)` or `FillAsync(Secrets.Get(name))` |
| `press` on a node | `PressAsync(key)` |
| `select`, `check`, `uncheck`, `clear` | `SelectOptionAsync(value)`, `CheckAsync()`, `UncheckAsync()`, `ClearAsync()` |
| `scroll_to` a node | `ScrollIntoViewAsync()` |
| `upload` a node, one file or several | `SetInputFilesAsync("fixtures/photo.png")`, or a list for several files |
| `navigate`, `back` | `App.OpenAsync(url)`, `App.BackAsync()` |

No line: `type` or `press` with no target, `resize_viewport` (set the size with `Browser.SetViewportAsync` on the web engine), `switch_tab` and `close_tab` (`Browser.Tabs()[tab - 1].ActivateAsync()` and `.CloseAsync()` on the web engine), a `type` whose node is no input and took the value through the keyboard, the point tools, `tap`, `double_tap`, or `right_click` with
`modifiers` (a locator tap takes none), a `drag` whose either end has no locator, `scroll`, and `scroll_to` a text.

## Workflow

The loop is:

1. Read topic `writing-tests` before you write or edit any test
   (`e2e://guide/writing-tests`, or `e2e guide writing-tests`); the
   server's instructions and every `open_session` result say so too. Then,
   before `open_session`, create the target's test class with its usings and
   the test method, and open the screen it covers. Then `open_session`,
   which opens the app, and go to that screen. Actions that only got you
   there, such as a sign-in the test's setup replaces, stay out of the test
   when its opening reaches that screen directly; otherwise they are its
   first steps. Node ids are valid only for the newest observation; an
   action reports what changed, so `observe` again before using new ids.
   By target:
   - Web: an `E2ETest` class (topic `writing-tests`) whose test opens the
     screen with `App.OpenAsync("/settings/members")`. After `open_session`,
     `call {tool: "navigate", args: {url: "<the path App.OpenAsync names>"}}`.
   - iOS or Android: a `MobileAppTest` class (topic `mobile`) whose test opens
     the screen with `Device.OpenLinkAsync`, or starts on the launch screen
     when the app has no link for it or attaches in the DevFlow preview,
     where `OpenLinkAsync` fails with `UNSUPPORTED_CAPABILITY`. After `open_session`, take the shortest
     path from the launch screen; the actions that took it are the test's
     first steps unless a link reaches the screen.
   - Windows: a `WinAppTest` class (topic `windows`). A desktop app has no
     path: `App.OpenAsync()` relaunches it, and `WinAppTest` already does
     that before each test when the target names `app.appPath`; a target with
     only `app.bundleId` attaches to the running app, so the test starts
     where the walk left it. After `open_session`, take the shortest path from
     the launch window; those actions are the test's first steps.
2. Walk the flow one screen at a time, and write each screen's steps into
   the file before you leave it. Do not walk the whole flow first and write
   the test from memory afterwards. Each step is one of two kinds:
   - An `Agent.ActAsync` goal, the default for user flows whenever
     `e2e.config.json` configures a model or custom executor: write the goal
     with the words on screen and its values in `Params`, then walk its path
     in the session. Those actions stay out of the test, and so do the test
     lines they print.
   - A `Screen` line only for low-level mechanics that are themselves under
     test (such as an empty submit, a keyboard shortcut, or a drag offset), a
     sign-in form in a setup test, or a project with no model configured. A
     value alone is not a reason: a goal takes it in `Params`. Act on the
     control by node id, then copy the `Test line:` the action printed into
     the file. Its locator matched that control alone on the live screen.
     When the action prints `No test line:` instead, the reason says why; for
     a control no locator found alone, try one with `locate`.

   With several `Screen` steps on one screen, take their actions, then add
   the lines they printed in one edit. A `Test line:` repeats one action; it
   is not the test's final shape. When its locator is already in the test,
   name it once in a local variable and use the name in both places.

   Reading the app's source tells you the flow; it is not the walk. The
   names a user sees on the live screen are the locators, and a
   `data-testid` from the source stays the last resort.
3. When the outcome shows, add its check before the next step: an
   `Expect.That` on a locator you tried with
   `call {tool: "locate", args: {...}}`, or an `Agent.AssertAsync`.
   One match: use the printed `Screen.GetByRole(...)` call. Zero or several:
   adjust before writing it; the same failure would hit the test as
   `LOCATOR_NOT_FOUND` or `LOCATOR_AMBIGUOUS`. A role query's `name` matches
   the accessible name only, while `observe` shows a `status`, `alert`, or
   `listitem` by its text: `status "Saved."` on an unlabelled status is its
   text, so match it with `Screen.GetByRole("status").Filter("Saved.")`
   or `Screen.GetByText`.
   Write the class as topic `writing-tests` ("Structure") shapes it: one
   class per feature, a test method named for the one behavior it
   verifies, and each check (`Agent.AssertAsync`, or an `Expect` you tried
   first) in its assert block, after every step. A walk that goes on to a
   second behavior goes on into a second test method in the same class,
   with its own assert block: `navigate` back to the path its
   `App.OpenAsync` names first, so its lines run from the state the test
   starts in.

   When the walk ends, the test is written and every locator you copied
   from a `Test line:` or a `locate` result has matched once; the first run
   checks the rest, such as a `.Filter()` you wrote yourself. If you missed
   a line, `test_lines` returns every line printed so far, in order, the act
   goals' paths included. One walk, in order:

   ```text
   write   MembersTests.cs: usings, the test method Invites_a_member_as_an_editor, App.OpenAsync("/settings/members")
   call    open_session, then navigate {url: "/settings/members"}   its line is the App.OpenAsync already written
   edit    + await Agent.ActAsync("invite {email} as an editor", new ActOptions { Params = new Dictionary<string, object?> { ["email"] = "ada@example.test" } });
   call    tap, type, select, tap                   the goal's path; its test lines stay out
   call    locate {role: "status"}                  1 node matches, text "Invite sent"
   edit    + await Expect.That(Screen.GetByRole("status")).ToContainTextAsync("Invite sent");   in the assert block
   write   + the test method Clears_the_filter_with_Escape, App.OpenAsync("/settings/members")
   call    navigate {url: "/settings/members"}      the new test's fresh start
   call    type {target: "n40", text: "grace"}     exact key mechanics under test; prints the test line below
           Test line: await Screen.GetByRole("searchbox", "Search members").FillAsync("grace");
   call    press {target: "n40", key: "Escape"}    prints the test line below
           Test line: await Screen.GetByRole("searchbox", "Search members").PressAsync("Escape");
   edit    + those lines, binding the repeated searchbox locator to a local variable
   call    locate {role: "searchbox"}               1 node matches
   edit    + await Expect.That(searchbox).ToHaveValueAsync("");   in the assert block
   ```

   Before the first run, read the file once from the top: each test's checks
   sit together at its end, each name states one outcome, no locator is
   written out twice in one test, and no block of steps repeats across tests
   (topic `writing-tests`, "Structure").
4. Run only that test from the shell:
   `dotnet test --filter "FullyQualifiedName~<Class>.<Method>"` (topic `debugging`,
   "Rerunning a test while you fix it"). On a failure, fix from the exception
   and the trace page (topic `debugging`), then rerun it the same way. To see a screen the evidence leaves out, go
   straight to it instead of walking the flow again from the start:
   `navigate` to its path, then `observe` and `locate`. On a device, a session
   starts on the launch screen of the pinned app, launched fresh. A second
   session on a device target fails with `ENGINE_IN_USE` until the first
   closes.
5. Leave the session open through those runs, on the screen under test,
   wherever Rules lets a run go beside it, so step 4's live look needs no
   new session. `observe` does not reload: `navigate` even to the screen
   the session is on when the run or a fix may have changed what it shows.
   A live look's actions print test lines too: copy a fixed line from its
   action, since `test_lines` also lists the looks after the first walk.
   `close_session` once the test passes.

## Rules

- A session ends when you close it, after 30 minutes without a call, or after
  4 hours. A secret value never leaves the server: every output shows it as
  `<secret:name>`.
- Nothing a session does is recorded as a test result, and only a test it runs
  with `open_session {test}` reads or writes the replay cache. A session
  writes no trace page, and `e2e mcp` takes no `--trace`, `--video`, `--debug`,
  or `--ai-trace`, as upstream. A session is for looking and trying; the test is
  the file you write as you walk.
- On the web, a session can stay open while `dotnet test` runs, as long as
  both reach the app. `app.command` starts the app once for the process that needs it, so a
  session and a `dotnet test` run in another process each start their own
  (point both at a fixed port with `reuseExisting`, or start the app
  yourself). On mobile,
  close the session before each run: a session and a run on one device fight
  over it. It can stay open only on a device no run uses.
- Parallel agents (subagents) share one server: each opens its own session
  and passes its session id to every `tools`, `call`, and `close_session`.
  A call may leave `session` out only while one session is open.
- `NO_SESSION`: call `open_session` first, or the session named has ended
  (the message says why). `SESSION_REQUIRED`: several sessions are open;
  pass `session`. `SESSION_OPEN`: all slots are taken (`--max-sessions`).
  `CONFIG_IN_USE`: sessions open at once share one config. `UNKNOWN_TOOL`: the name is not in this session's catalog;
  the message lists what is.

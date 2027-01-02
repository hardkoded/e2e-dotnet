# Driving the app over MCP

`e2e mcp` serves an e2e project to a coding agent over MCP (stdio). The
coding agent will drive the app the way the testing agent does, write a test
as it walks the flow, and check its locators before writing them.
Running tests and reading a failed run stay with `dotnet test`.

**In the .NET port** a session drives one target of `e2e.config.json`: the one `open_session` names with `target`, or the one `e2e mcp --target` names, or the only one the config declares (several without a name is `TARGET_REQUIRED`).

- `web`: a Chromium browser.
- `ios` or `android` with `app.bundleId` or `app.appPath`: a local simulator or
  emulator through `MobileEngine` (Node 22.12 or newer, a booted device,
  `E2E_MOBILE_DEVICE`), or a hosted Limrun device (`E2E_MOBILE_PROVIDER=limrun`)
  or the MAUI app you launched (`devflow`); see [mobile.md](mobile.md).
  `open_session` leases the device and the lease bills until `close_session`
  releases it: close sessions you no longer need. The idle timeout, the
  four-hour limit, and a server shutdown release it within `cleanupTimeout`;
  a failed or late release is a `Cleanup:` line in the result, and the device
  may stay leased until the provider's own limit. No `navigate` tool.
- `windows` with `app.appPath` or `app.bundleId`: `WinAppEngine`, on Windows
  only, on an unlocked desktop (see [windows.md](windows.md)). It launches the
  app before the first observation. No `navigate` tool.

Not ported: the project's own tools. `e2e init --yes` registers the server in
`.mcp.json`, `.cursor/mcp.json`, and `.codex/config.toml` (Codex).

## Contents

- Setup
- Driving from the shell: `e2e session`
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

Codex reads `[mcp_servers.e2e]` from `.codex/config.toml` in a trusted project;
`e2e init --yes --skills none --mcp .codex/config.toml` adds it. OpenCode reads
`{ "mcp": { "e2e": { "type": "local", "command": ["e2e", "mcp"] } } }` from
`opencode.json`, which `e2e init` does not write. Start a new session after
registering so the tools load.

Sessions run on the project's config (`e2e.config.json`). In a project
without one, plain `open_session` fails with `CONFIG_NOT_FOUND`; name the
engine instead: `open_session {engine: "@e2e-dev/web", app: {url: "http://localhost:3000"}}`,
or `{engine: {package: "@e2e-dev/mobile", options: {platform: "ios"}}, app: {bundleId: "<app>"}}`.
The port has no package loader, so `engine` names a built-in engine:
`@e2e-dev/web`, `@e2e-dev/mobile` (`options.platform` `ios` or `android`), or
`@e2e-dev/desktop` (`options.platform` `windows` or `macos`). A mobile engine's
`options.device` is a factory call that names a hosted device provider the port
ships, `{package: "@e2e-dev/limrun"}` or `{package: "@e2e-dev/devflow"}`, and
its `options` (`region`, `hardTimeout`, `ios`, `android`; `host`, `port`,
`useBroker`, `brokerPort`, `appName`). A web engine's `options.browser` is the
same kind of call for a hosted browser, `{package: "@e2e-dev/kernel"}`
(`KERNEL_API_KEY`; the create-browser body in snake_case, plus `scope` and
`replay`), `{package: "@e2e-dev/testmu"}` (`LT_USERNAME`, `LT_ACCESS_KEY`), or
`{package: "@e2e-dev/revyl/web"}` (`options.app` and `options.url` are required).
To work in a macOS app the user already has open (their documents and
signed-in accounts), attach to it:
`{engine: {package: "@e2e-dev/desktop", options: {platform: "macos", attach: true}}, app: {bundleId: "com.apple.Notes"}}`.
Closing the session leaves that copy open; with no copy running, the session
launches one and quits it at the end, and the opening text says how the app
opened. A test run takes `attach` too, on macOS. A desktop
engine also takes `options.physicalInput: true` here, on macOS and on Windows,
for steps that need the real pointer and keyboard (on Windows also any key into a WinUI or WPF app). For a desktop app on this
computer with no project at
all, the consumer skill `desktop-computer-use` walks through the same
`open_session` (installed separately; it is not bundled or printed by
`e2e guide`).
Any other package or export, or an option the provider does not take, is
`INVALID_ARGUMENT`. `app` takes any key of a
config target's `app`. That session has no credentials, secrets, or project
tools; `engine` excludes `target`, `config`, and `test` and is refused where a
config file exists. `dotnet test` and `open_session {test}` still need a
config, so set the project up before writing tests (topic `setup`).
`open_session {config}` and `--config` take an absolute path or one relative to
the server's working directory (`cwd` in the client's MCP config).

The error names a config found one level down, or in `apps/` or `packages/`, and how to
reach it.

Flags: `--config <path>`, `--target <name>`, `--headed`, `--max-sessions <n>`
(default 4). Stdout carries only the protocol; secret values print as
`<secret:name>`.

Full reference: docs/coding-agents.mdx.

## Driving from the shell: `e2e session`

When the client has no MCP server, `e2e session` drives the same live session from a shell over a detached background daemon. The first `open` starts the daemon for the project config (or the current directory when there is no config); later commands talk to it over a user-private Unix socket or Windows named pipe with a bearer token. It exits once no sessions, calls, or connections remain.

```bash
e2e session open [--target <name>] [--headed] [--config <path>]
e2e session open --engine @e2e-dev/web --url http://localhost:3000
e2e session list [--all] [--json]
e2e session tools [tool] [--session <id>] [--json]
e2e session call <tool> [args-json] [--session <id>] [--file <field=path>] [--out <path>] [--json]
e2e session close [--session <id>] [--all]
```

- `open` accepts `--config`, `--target`, `--headed`, `--path`, `--test` (one test to run first, matching `open_session {test}`), `--engine` with `--url` or `--app <json>`, and `--json`. In the port, `--engine` package names are built-in platforms.
- `tools` lists the catalog or one tool's contract; `call` validates arguments, runs the tool, and prints its redacted result. Pass arguments as JSON or `-` for stdin, or `--file <field=path>` (use `field=-` for stdin). Inline images save at mode `0600` to `--out <path>` or the session artifact directory.
- `close` ends one session, or every session with `--all` (which stops the daemon). With `--json`, every command prints one object: `{ "ok": true, ... }`, or `{ "ok": false, "code", "category", "message" }`; a failed `call` also carries `sessionId` and `content`.
- The daemon keeps the environment of the `open` that started it. Set `E2E_SESSION_DIR` to move its sockets, metadata, and redacted crash logs; on POSIX the directory must be owned by you with mode `0700`, and short enough for a Unix socket path. A `SIGINT` during a call cancels that call and exits `130`, leaving the session open.
- The port has no `run_code`, held-test `--attach`, or JS project tool factories in `e2e session`; use the catalog tools the session lists.

## Tools

Four tools on the server registered as `e2e` (`mcp__e2e__open_session` in
Claude Code; when another server offers a tool with the same name, use the
`e2e` one): `open_session`, `tools`, `call`, and `close_session`. Everything a
session does is a catalog tool run through
`call {tool: "tap", args: {target: "n42"}}`; `tools` lists the catalog and
`tools {tool}` shows one tool's description and argument schema.

- `open_session`: `target` when the config has several; `path`
  (`"/settings/members"`) opens that page instead of the root, so pass it
  whenever you know the page (`test_lines` then starts with
  `await Screen.NavigateAsync("/settings/members");`; refused with `test`, with no
  `app.url`, or with no `navigate`); `headed: true` when the user wants to
  watch; `test` runs one NUnit test first (Fixing a failing test). The config
  reads the MCP server's environment, not your shell's. A device target needs
  `app.bundleId` or `app.appPath`; with only `bundleId`, e2e installs no build.
- `observe`: one node per line as `#id role "name" ...`. Node ids are valid
  only for the newest observation; an action reports what changed. A large
  screen is folded: hidden nodes and long runs of like nodes (rows, cells)
  become one line that starts with `…` and counts them. Focused or selected
  nodes survive a fold when at most three visible nodes carry that state, but
  the final 250-line or 24,000-character cap can still omit them. Read omitted
  nodes with `locate` or `run_code`
  (`AllTextContentsAsync()`, `CountAsync()`, `Screen.TreeAsync()`); they keep
  their ids, and action results still report their changes.
- `call` fails with `INVALID_ARGUMENT` for a wrong type or an argument the tool
  does not declare. `back` and `dismiss_keyboard` drop any they are given.

The server has no tool that runs tests. Run the suite or one test in your own
shell with `dotnet test --filter`, and use `open_session {test}` to stop on the
screen where one NUnit test passed or failed.

Resources: `e2e://guide/<topic>` holds one topic (`e2e guide <topic>` prints
the same); an unknown topic fails with `UNKNOWN_TOPIC`.

### Fixing a failing test

When a run's evidence leaves out a screen the fix needs (topic `debugging`),
build the test project and `open_session {test: "Shop.CheckoutTests.MemberChecksOut"}`:
the test runs as `dotnet test` would and the session opens on the screen where
it passed or failed. `observe` and `locate` there, act out the test's next
lines (where a printed `Test line:` differs from the test's, use the printed
one), edit the test, then `close_session`, rebuild (restart the server for the
new build), and open it again. `test_lines` returns only the lines after the
test stopped. `test` must name one test: several fail `TEST_AMBIGUOUS`, and a
test that starts from a saved session (`[E2ESession]`) fails
`SESSION_TEST_UNSUPPORTED`; fix those with `dotnet test`. A test marked
`[Property("E2E.Fail", "reason")]` reads `failed as expected`, or
`UNEXPECTED_PASS` when it passes; `dotnet test`'s verdict is unchanged.

Full reference: docs/coding-agents.mdx.

## The catalog

What an engine lacks is missing from its catalog, and `tools` shows what this
session has. Gotchas:

- On an engine that declares `TapModifiers` (web), `tap`, `double_tap`, and
  `right_click` take `modifiers` (`Shift`, `Control`, `Alt`, `Meta`,
  `ControlOrMeta`).
- `type` takes the whole value; with a `target` it replaces the field's value
  unless `replace` is `false`, which taps the field and inserts at the caret the
  tap places (test line `TapAsync(); await Screen.Keyboard.TypeAsync(...)`).
  Without a `target` (web) it types into whatever has focus, and `replace` clears
  first. `type_secret {target, name}` appears only when the config declares
  `credentials` or `secrets`.
- `navigate` opens a path or an http or https URL; any other scheme is
  `POLICY_DENIED`. `screenshot {path?}` shows the screen as drawn; `path` must be a
  `.png` inside the project, not hidden. It is checked as the filesystem spells
  it and saved to that spelling, whose absolute path comes back; one the
  filesystem cannot resolve (a symlink loop, an unreadable directory) is
  `INVALID_ARGUMENT`.
- `resize_viewport` (200 to 4096 per side), `switch_tab {tab}` and `close_tab`
  (numbered from 1; the last tab stays), and `dismiss_keyboard` print no test
  line: set the size in a test with `WebContext.SetViewportAsync`, switch with
  `(await WebContext.ScreensAsync())[tab - 1].ActivateAsync()`. The point tools (`tap_at`,
  `type_at`, ... in the latest `screenshot`'s pixels, a last resort for a canvas
  or a map) print the listed control under the point (`type_at`, `press_at`,
  and `select_at` always act on that control), or the bare
  `Screen.TapAtAsync` / `Screen.SwipeAsync` call where the engine takes the
  bare point; before the first screenshot they print nothing (see Test
  lines).
- `locate {role? name? text? label? placeholder? testId? exact?}` tries a
  locator (see Workflow). `upload {target, files}` takes project-relative or
  `sample:<name>` files. `start_recording` and `stop_recording` save video
  under `.e2e/videos/`; recordings are not masked.

A failed action starts with the tool, the node, and the code
(`tap n9999 failed: LOCATOR_NOT_FOUND: ...`) and still reports the screen
changes.

Full reference: docs/coding-agents.mdx.

### Test lines

Each action answers with `Test line: await Screen.GetByRole("button", "Sign in").TapAsync();`
after the first line of its result. `test_lines` returns every line so far; a
fresh session opens the draft with `await App.OpenAsync();`. Split a new
recording into tests, one behavior each with its checks at the end (topic
`writing-tests`, "Structure").

- The locator comes from the node as the newest observation listed it: role and
  name, label, placeholder, text, then test id; the first that matches the node
  alone wins. The test id is read off the live node those queries reach, and only
  when that node is certainly the one listed, so a node with only a test id and a
  role `GetByRole` does not take gets no line. Twins are counted in the node's
  own frame, and only within the first 50 matches. Twins are narrowed to the visible ones
  (`new RoleOptions { Visible = true }`), then under a container
  (`GetByRole("listitem").Filter("Offer B").GetByRole("button", "Reserve")`),
  then by position (`.Nth(1)`, with a comment). `locate` searches the main
  document; a line searches the document of the node it came from.
- For a control inside an observed web iframe, the line starts with
  `((WindowScreen)Screen).Members<WebScreenMembers>().FrameLocator(...)`, once per frame.
  The test file needs `using E2E.Engine;` for `WebScreenMembers`. A comment flags a frame selected by position. If a selector is
  redacted, an iframe sits in a shadow root, or the engine can't verify the path, the action
  still runs. MCP reports `No test line` and leaves a comment in the draft.
- Inside a frame, `type_secret`, `upload`, and typing a configured username with `type` or
  `type_at` leave only a comment in the draft. The action still runs. On replay, the same
  frame selector could send credentials, secrets, or files to a different site.
- When nothing reaches the node alone, the result says `No test line:` and why,
  and the draft shows a `//` comment. A line that would fail is never printed;
  a failed action prints none.
- A fill names `Credentials.User(name).Username`, `.Password`, or
  `Secrets.Get(name)`, never a value. A `navigate` on the app's origin is
  `Screen.NavigateAsync("/settings")`; `back` is `Screen.BackAsync()` when the engine takes the `back` verb, and has no line when it does not.
- A point tool prints the line of the listed control under its point:
  `tap_at` and `hover_at` as `TapAsync()` and `HoverAsync()` and `drag_at`
  as `DragToAsync(...)` where the engine cannot take the bare point, and
  `type_at` as `FillAsync(...)` (or `TapAsync()` and `Screen.Keyboard.TypeAsync(...)` with `replace: false`), `press_at` as `PressAsync(key)`, and
  `select_at` as `SelectOptionAsync(...)` whatever the engine's bare-point
  support, since they always act on that control. A bare `tap_at` prints
  `Screen.TapAtAsync(new Point(x, y))` in CSS pixels (even on nothing
  listed, on an engine that takes the bare tap, such as web), and a
  `swipe_at` prints `Screen.SwipeAsync(new SwipePathOptions { From = ..., To = ... })`,
  each with a comment that a bare point holds only while the layout does.
  A bare hover or drag prints no line and says why, as does a point on
  nothing listed for a verb that needs a listed control and a `type_at`
  the node took through the keyboard; before the first screenshot a point
  tool prints nothing. A bare point line names `Point` from `E2E.Engine`,
  so the test file needs that `using`.
- No line: `type` or `press` with no target, a click with
  `modifiers`, a `drag` whose either end has no locator, `scroll`, and
  `scroll_to` a text.

## Workflow

The loop is:

1. Read topic `writing-tests` before you write or edit any test
   (`e2e://guide/writing-tests`, or `e2e guide writing-tests`); the
   server's instructions and every `open_session` result say so too. Then,
   before `open_session`, create the target's test class with its usings and
   the test method, and open the screen it covers. Then `open_session`, and go
   to that screen. Actions that only got you there, such as a sign-in the
   test's setup replaces, stay out of the test when its opening reaches that
   screen directly; otherwise they are its first steps. Node ids are valid
   only for the newest observation, so `observe` again before using new ids.
   By target: web, an `E2ETest` class that opens the screen with
   `Screen.NavigateAsync("/settings/members")` (then `navigate` to that path in the
   session); iOS or Android, a `MobileAppTest` class (topic `mobile`) that opens
   it with `Screen.NavigateAsync` or starts on the launch screen, where the
   DevFlow preview's `Screen.NavigateAsync` for a deep link fails with `UNSUPPORTED_CAPABILITY`, so the
   actions from the launch screen are the test's first steps; Windows, a
   `WinAppTest` class (topic `windows`), where `App.OpenAsync()` relaunches the
   app (a target with only `app.bundleId` attaches to the running app, so the
   test starts where the walk left it).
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
     the file. When it prints `No test line:`, the reason says why; for a
     control no locator found alone, try one with `locate`.

   A `Test line:` repeats one action; it is not the test's final shape: name a
   locator already in the test once in a local variable. Reading the app's
   source tells you the flow; it is not the walk. The names a user sees on the
   live screen are the locators, and a `data-testid` stays the last resort.
3. When the outcome shows, add its check before the next step: an
   `Expect.That` on a locator you tried with
   `call {tool: "locate", args: {...}}`, or an `Agent.AssertAsync`.
   One match: use the printed `Screen.GetByRole(...)` call. Zero or several:
   adjust before writing it; the same failure would hit the test as
   `LOCATOR_NOT_FOUND` or `LOCATOR_AMBIGUOUS`. A role query's `name` matches
   the accessible name only, while `observe` shows a `status`, `alert`, or
   `listitem` by its text: match an unlabelled status with
   `Screen.GetByRole("status").Filter("Saved.")` or `Screen.GetByText`.
   Write the class as topic `writing-tests` ("Structure") shapes it: each check
   in its assert block, after every step. A second behavior goes into a second
   test method with its own assert block: `navigate` back to the path its
   `App.OpenAsync` names first (on a device or Windows target, which has no
   `navigate`, return to the starting screen with the app's own controls or a
   new session). One walk, in order:

   ```text
   write   MembersTests.cs: usings, the test method Invites_a_member_as_an_editor, Screen.NavigateAsync("/settings/members")
   call    open_session, then navigate {url: "/settings/members"}   its line is the App.OpenAsync already written
   edit    + await Agent.ActAsync("invite {email} as an editor", new ActOptions { Params = new Dictionary<string, object?> { ["email"] = "ada@example.test" } });
   call    tap, type, select, tap                   the goal's path; its test lines stay out
   call    locate {role: "status"}                  1 node matches, text "Invite sent"
   edit    + await Expect.That(Screen.GetByRole("status")).ToContainTextAsync("Invite sent");   in the assert block
   write   + the test method Clears_the_filter_with_Escape, Screen.NavigateAsync("/settings/members")
   call    navigate {url: "/settings/members"}      the new test's fresh start
   call    type {target: "n40", text: "grace"}      the filter is filled first; prints Test line: ...FillAsync("grace");
   call    press {target: "n40", key: "Escape"}     the key under test, on the same field; prints Test line: ...PressAsync("Escape");
   edit    + both lines (FillAsync, then PressAsync), then the assertion on a locator tried with locate
   ```

   If you missed a line, `test_lines` returns every line printed so far. Before
   the first run, read the file once from the top: checks together at each
   test's end, no locator written twice, no block of steps repeated (topic
   `writing-tests`, "Structure").
4. Run only that test from the shell:
   `dotnet test --filter "FullyQualifiedName~<Class>.<Method>"` (topic `debugging`,
   "Rerunning a test while you fix it"). On a failure, fix from the exception
   and the trace page, then rerun it the same way. To see a screen the evidence
   leaves out, `navigate` to its path, then `observe` and `locate`, or use
   `open_session {test}` (Fixing a failing test). On a device, a session starts
   on the launch screen of the pinned app, launched fresh; a second session on a
   device target fails with `ENGINE_IN_USE` until the first closes.
5. Leave the session open through those runs, on the screen under test,
   wherever Rules lets a run go beside it. `observe` does not reload:
   `navigate` even to the screen the session is on when a run or a fix may have
   changed what it shows (a device or Windows session has no `navigate`: close
   and open a new session). A live look's actions print test lines too: copy a
   fixed line from its action, since `test_lines` also lists the looks after
   the first walk. `close_session` once the test passes.

## Rules

- A session ends when you close it, after 30 minutes without a call, or after
  4 hours. A secret value never leaves the server: every output shows it as
  `<secret:name>`.
- Nothing a session does is recorded as a test result, and only a test it runs
  with `open_session {test}` reads or writes the replay cache. A session
  writes no trace page, and `e2e mcp` takes no `--trace`, `--video`, `--debug`,
  or `--ai-trace`, as upstream. The test is the file you write as you walk.
- On the web, a session can stay open while `dotnet test` runs, as long as
  both reach the app. `e2e mcp` starts no app from the config file, so start
  the app yourself. On mobile, close the session before each run: a session and
  a run on one device fight over it. It can stay open only on a device no run
  uses.
- Parallel agents (subagents) share one server: each opens its own session
  and passes its session id to every `tools`, `call`, and `close_session`.
  A call may leave `session` out only while one session is open.
- Session errors (`NO_SESSION`, `SESSION_REQUIRED`, `SESSION_OPEN`,
  `CONFIG_IN_USE`, `UNKNOWN_TOOL`) say what to pass or close in their message;
  the full list is in docs/coding-agents.mdx ("Server flags and session errors").

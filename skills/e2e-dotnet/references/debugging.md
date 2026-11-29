# Debugging a failing run

Paths below sit under the configured `output` directory; `.e2e` is the
default.

## Contents

- Read the failure
- Rerunning a test while you fix it
- The trace page
- For scripts: report.json
- Error codes
- Watch it happen
- Tools
- Timings and transcripts
- Model calls
- Flaky tests
- Is it the app?

## Read the failure

1. Open the trace page of the failed attempt, `.e2e/results/<result>/trace.md`
   ("The trace page"). `<result>` is the test class, the first words of the
   title, and a hash of both, such as
   `carttests-shop-carttests-checks-out-1a2b3c4d5e6f7a8b`. A session you start
   yourself with `E2ESession.StartAsync` names the class with
   `E2ESessionOptions.TestFile`; without it, the title alone sets the name.
   The page names the error and the line to look at, and lists every step. The
   test runner prints the exception too. An `E2EException` has a `Code`; read it
   first, then the message. `AgentException.Blocked` is true when credentials,
   the environment, test setup, or the step's budget stopped the step rather
   than the app.
2. A failed locator expectation says what it expected and the last value it
   read, with the match count (`expected: ...`, `observed: ... (match count 1)`).
   Compare that value with the expectation before you change either. The
   exception's `Details` holds the same facts: `Locator`, `Expected`,
   `Observed`, `Matches`, and for a locator `Role`, `Name`, `TestId`, and
   `WaitedMs`.
3. A failed agent step carries the model's explanation. A passing act's
   `ActResult.Cache` tells whether the step replayed, and why a replay missed
   (below). Only `e2e explore` prints the run summary line
   `Cache  4 replayed · 1 handed off · 1 missed · 1 not saved`; a test run does
   not.

Fix from that evidence, never by walking the flow again from the start over
MCP: the run already saw every screen up to the failure.

- Fix every line it covers, not only the failing one. `Observed` is what the
  screen showed; a node under `Closest to what the locator asked for` is most
  likely what a failed locator meant; the screen at failure (also
  `screen-at-failure.txt`) holds the names the rest of that screen's lines need.
- A test stops at its first failed step (`Expect.Soft` lets it go on), and
  every wrong line after it costs another run. Check the lines after it against
  the screen at failure, the app source, or a live session before rerunning.
- For a screen the evidence and the source leave out, look live (topic `mcp`):
  open or reuse a session, go straight to that screen, then `observe` and
  `locate`. On the web, `navigate` to the path of the URL under `Screen at
  failure`, and tap only to reach a state no URL opens. `e2e mcp` also opens a
  device session, which starts on the pinned app launched fresh.
- Then rerun the class (topic `mcp` says when a session must close first).

For more than the page tells, read `.e2e/report.json` or use the runner's own
output: `dotnet test --logger "console;verbosity=detailed"` or a `trx` logger
(on MTP `--output Detailed` and `--report-trx`; topic `running`). To see the
screen the agent reads, call `await screen.DebugAsync()` in the test, or
`await screen.TreeAsync()` for the text.

## Rerunning a test while you fix it

- Filter by class and method, not the whole project:
  `--filter "FullyQualifiedName~<Class>.<Method>"`. A filter that matches no
  test runs nothing, so check the name after a rename.
- Set `"actionTimeout": 5000` in the config (or `ActionTimeout` on the fixture)
  so a missing locator fails in 5 s instead of 30 s. Keep it above the slowest
  screen load; a call's own `Timeout` wins; `Expect` defaults to 5 s.
- Keep the replay cache on (`read-write` locally; never `E2E_NO_CACHE=1` on
  every edit). A failed run keeps every `ActAsync` that a wait or check
  confirmed after it, and reruns only the new, changed, failed, or handed-off
  goals. Give the command a timeout longer than the test: a killed run saves
  nothing.
- Do not rename the test, its class, a goal's instruction, its `Params`, or the
  agent's `context` once a goal passes: each is part of the cache key. Fixing a
  locator or an assertion keeps the recordings.
- Take `[Retry]` off while you iterate: outside `cache.strict`, a retry never
  replays.
- Once the test passes, put `actionTimeout` back and run it once with
  `E2E_NO_CACHE=1` to confirm the agent still reaches it live.

Full reference: docs/features/caching.md.

## The trace page

`trace` is `E2E_TRACE` for one run, or `trace` at the config root, on a target,
or in a fixture's `Trace` property: `off`, `on`, `retain-on-failure` (the
default), `on-first-retry`, `on-all-retries`. A kept attempt writes
`trace.md` when its session is released, beside the `attempt-<n>` directories.
A retry is its own attempt, and the page tells every attempt the test has had:
a test that passed on a retry reads "Passed after 1 failed attempt" with the
last failure; one that failed every attempt says whether they failed alike (evidence
of a bug rather than a flake, not proof: a timing-sensitive test can time out
twice under load). The time and verdict come from the attempt that decided the
outcome (`Outcome.Verdict`): a test that failed (or timed out) and whose retry
was interrupted stays `failed` (or `timed-out`), as upstream's `retryVerdict`
reads it; one whose first attempt was interrupted is `interrupted`. Open the
file; there is no viewer. In order:

1. The title, file, status, duration, and `Ran on:` (browser, user agent, device).
2. The error code and message, then `Expected:`, `Observed: ... (1 match)`,
   `Asked for:`, `Waited:`, `Look at:` (the test line the failure unwound
   through, else the failing step's line), `Also skipped:` (the test called
   `Skip` and still failed), and after a retry whether every attempt failed alike.
3. `## Steps`: one line per step, such as
   `2. ✗ \`locator.tap\` \`getByRole("button", "Save")\` (108ms) — **TIMEOUT** — \`Tests/CheckoutTests.cs:42\``,
   with the model calls of an agent step, the hook the step ran in (`in
   beforeEach` from an NUnit `[SetUp]` or xUnit `InitializeAsync`, `in
   afterEach` from `[TearDown]` or `DisposeAsync`), and `, video 0:12` when a
   video is recorded. A `Browser` or `Device` call is a step too
   (`browser.goto`, `browser.route`, `device.openLink` with the link stripped of
   userinfo, query, and fragment, `device.setNetwork`); `browser.waitForURL` and
   `locator.waitFor` count as a verification. `ClickAsync` and `DblClickAsync`
   are `locator.click` and `locator.dblclick` steps. Under a step:
   - the node a locator action landed on, with `appeared after 340ms` when it
     was not there at once;
   - for an assertion or `WaitForAsync`, what it read while it waited
     (`expect gave up after 16 reads in 1.6s: text "0 remaining" (1 match) x16`).
     One value throughout means a wrong expectation, a broken app, or one
     slower than the timeout; changing values mean a race;
   - what the app logged meanwhile (`✗ network error: POST /api/save 500`,
     `✗ uncaught error`, `⚠ console warning`, `ℹ console`). The internal list
     reporter and Markdown renderer quote the first 3 errors, but no command
     prints either today and `trace.md` does not hold them;
   - where the page went (`↪ navigated to /login`, a new tab, a loaded frame).
     A navigation the test asked for (`App.OpenAsync`, `Browser.GotoAsync`,
     `ReloadAsync`) is the step itself and is not listed;
   - for an agent step, the cache's decision (`cache: replayed 1 of 3 recorded
     actions, then the agent took over: ...`), the model the recording was made
     with, and the entry file;
   - how the screen changed since the step before (`screen: 2 changes since
     step 3`); `unchanged` after an action means it had no visible effect;
   - the explanation of a step that failed.
4. `## App log`, `## Agent turns of step N`, and `## Screen at failure`, when
   recorded. `App log` lists up to 50 lines (errors and warnings first) with
   their step, `before step 1` for earlier ones; an attempt keeps 200 errors and
   warnings and 100 other lines, each cut to 300 characters. The web engine
   collects console output, uncaught exceptions, failed requests, and 4xx and
   5xx responses; the mobile and document engines report none. `Screen at
   failure` gives the URL, viewport, node count, a screenshot
   (`attempt-<n>/screenshots/failure.png`; none when the engine captures no
   pixels or cannot show that every secure field was masked), the nodes closest
   to what a failed locator asked for, and the screen as the agent reads it,
   one `#id role "name" text="..." [states]` per line (also in
   `attempt-<n>/screen-at-failure.txt`). The look is taken the moment the test
   body fails, before `[TearDown]` or `DisposeAsync`; a failure that first lands
   in the teardown, and an xUnit `Expect.Soft` failure (reported at dispose), is
   looked at after it. A crashed page leaves the section out.
5. `## Also failed` (another error, such as from cleanup) and `## Evidence`
   (the video).

`Agent turns of step N` shows the last 12 turns of the step that ended the
attempt, oldest first: tool calls (arguments cut to 200 characters), results
(cut to 600), and the loop's `[loop]` notes, among them `loop guard warned
before turn 5` and `the step was stopped before turn 7`. The built-in agent and
any `ToolLoop.CreateToolLoopExecutor` executor record them; an executor of your
own uses `AttachTurns`. What became of a step's recording is not recorded yet. (The caching page's
"agent turns are not recorded" means the recording, not this section.)
Text from the app is shown as code or escaped, and secrets are redacted. Add
`.e2e/results/` to `.gitignore`.

Full reference: docs/features/caching.md.

## For scripts: report.json

Every test process that starts a session writes `report.json` to the output
directory, in the versioned schema `schema/report-v1.schema.json` (packed in
the `E2E` package, the same schema upstream ships). It is rewritten atomically
after each attempt, so `run.finishedAt`, `run.durationMs`, and `run.status` are
those of the attempts so far. Two test processes sharing an output directory
overwrite one another's file.

```bash
jq '.run | {status, exitCode, errors}' .e2e/report.json
jq '.run.results[] | select(.status != "passed") | .attempts[-1]
    | {status, error, failure, steps: [.steps[] | select(.status != "passed") | {api, label, source, status, error}], artifacts}' .e2e/report.json
```

`run.exitCode` is the worst exit code of the results: 1 for a failed test, or
the category of an attempt error when worse (2 `configuration`, 3
`infrastructure`, 4 `internal`), and 130 for an interruption, whatever the
results say. A failed cleanup (a required video not finalized, a session that
did not close) adds the category of its `cleanup` error, usually 3, even when
the test passed; the test's own verdict stays. `run.status` is `passed` for 0,
`failed` for 1, `interrupted` for 130, `error` otherwise, and `blocked` when
every failing result carries a blockable code (exit 2 for
`AUTH_CREDENTIAL_UNAVAILABLE`, 1 for `STEP_BUDGET_EXHAUSTED`). `run.errors`
holds run-level failures; `run.summary` counts `passed`, `failed` (timed out
included), `interrupted`, `flaky`, and `skipped`, which add up to `selected`.

The last attempt of each failed result holds `error` (code, message, source
line, assertion details), `failure` (screen and screenshot artifact ids, `url`,
locator candidates), `steps` (the calls that led to it: `events` for what a step
did, polled, and where the app went; agent steps add `cache`, recent turns,
an `observation` event per look, an `engine` event per action, and `model`
events; `observationTruncated: true` means a semantic observation was
incomplete), `appLog` (each line's `step` is the step's `index`), and
`artifacts` (size and `sha256`).

A session you start yourself adds its attempt to that file too, and after
`DisposeAsync` settles `session.Report()` returns the attempt alone as a typed
`E2E.Reports.Report`, read-only, in C# casing
(`report.Run.Results[0].Attempts[0].Error`). Its status is the session's, not
your runner's test-body verdict, and artifact paths are relative to the results
directory. It returns `null` before the session is disposed and when the trace
page cannot be written. Use it, with `CloseSoftFailures()`, in a runner that
owns its reporting. A session from `E2EHost.OpenSessionAsync` also has `Steps()`
and `CloseAsync()` (see [host.md](host.md)).

Not in the port's report: serial groups (`run.serialGroups` is always empty),
`carried`, a step's `visionInput`, `visionDegraded`, and `visionOnly`, and the
model fields upstream measures (`peakTokensPerCall` reads 0). A judgment step
that failed before it read a screen has `observationRevision` `unrecorded`. See
`COMPATIBILITY.md` for the full list.

Full reference: docs/api/E2E.Reports/Report.md.

## Error codes

| Code | Usual cause | Fix |
| --- | --- | --- |
| `LOCATOR_NOT_FOUND` | Wrong role or name, inexact text, element off screen, inside an iframe (a plain query never enters one), page not open, or a `WaitForAsync` state that never held | Read the accessible name on the screen at failure; `exact: false` or a `Regex`; `Browser.FrameLocator` for an iframe (one from another site is left out of the agent's tree: pixels too); `App.OpenAsync` first. A filtered locator's message counts the nodes each filter step left |
| `LOCATOR_AMBIGUOUS` | Two matches (hidden duplicate, repeated label) | A name, a container scope, `Filter(...)`, `First()`, or `Nth(i)`. In a filtered locator's message, change the step where the count jumps or drops to 0 |
| `APP_NOT_OPEN` | A `Screen` call before `App.OpenAsync()` | Open the app first |
| `ASSERTION_FAILED` | Wrong expectation, or the state settles later than 5 s; for `AssertAsync`, a false judgment | Compare with the actual text in the message; `timeout` on the matcher; rewrite the statement. Do not loosen it to pass |
| `ASSERTION_INCONCLUSIVE` | The judge could not decide from what the screen shows | Reach the right screen first; make the statement concrete and visible. When the answer is in pixels (a chart, a canvas), pass `Vision = VisionMode.On` |
| `MODEL_OUTPUT_INVALID` | An `ExtractAsync` or `AssertAsync` answer failed after one repair round | Simplify the type or question; pick a stronger model |
| `ACTION_FAILED` | A locator action could not be done; read `InnerException` for `NOT_ACTIONABLE`, `ACTION_MAY_HAVE_COMMITTED`, or `OPERATION_TIMEOUT` | `Expect` the condition right before the action; close the overlay the message names |
| `NODE_STALE` | The element left the page, or a locator now matches a second element, before any input was sent. The step looks again | Usually nothing; if it repeats, make the locator match one element |
| `OPERATION_TIMEOUT` | A navigation or page read did not finish within `actionTimeout`; a page stuck in a script fails here. It is not retried | Look for a script that never ends or a request that never answers; raise `actionTimeout` only for a slow UI |
| `ACTION_MAY_HAVE_COMMITTED` | An action timed out after its input may have reached the page. Never repeated | Check the page state before you retry by hand |
| `EVALUATE_FAILED` | `Browser.EvaluateAsync` threw in the page, or the page replaced a built-in (such as `Map`) the engine needs | Fix the page code; do not replace built-ins the page shares with automation |
| `STEP_TIMEOUT`, `STEP_BUDGET_EXHAUSTED` | Goal too big or ambiguous, or a slow provider | Split the goal, use on-screen wording, add vocabulary in `context`; raise `maxSteps`, `maxModelCalls`, `StepTimeout`, or `judgmentTimeout` |
| `STEP_NO_CONCLUSION` | The agent used every model turn without calling `complete_step`. A failed verdict, not a budget stop | Split the goal or raise `maxModelCalls`; read the step's turns |
| `CONTEXT_OVERFLOW` | The provider refused the request as too large | Lower `agents.<name>.maxObservationBytes`, split the goal, or use a larger-context model |
| `MODEL_UNAVAILABLE` | No model is set and no replay finished the step (a model-less custom executor fails only `WaitForAsync` and `ExtractAsync`, unless it answers them itself as `E2E.Acp` does; `Explore` on one without `Extend` runs the built-in agent, which needs a model), or Copilot does not serve the model to the account (`model_not_supported`) | Set `agents.default.model`; for Copilot, pick an id the plan serves (`e2e models <login>`) |
| `MODEL_PROVIDER_FAILED` | Network error, 408, 409, 429, or 5xx after up to 5 transport retries, or no answer in 120 s (not retried) (exit 3); 401 or a missing key; 400 "not scoped to a workspace" (an `sk-ant-usr-` key); `NOT_LOGGED_IN` or `LOGIN_REQUIRED`; a 4xx naming the model | Check the provider's status and quota, then run again; set the provider's variable (remove a stale `apiKeyEnv`); use a workspace key or `provider: copilot`; `e2e login <provider>`; pick an id from `e2e models <login>`. Never rewrite tests to get around it |
| `MODEL_REFUSED` | The model refused the prompt (`content-filter`). Exit 1 | Rephrase the prompt or switch model |
| `INVALID_CONFIG`, `INVALID_ARGUMENT` | Unknown key or bad value in `e2e.config.json`; a step argument failed validation | Fix what the message names |
| `SECRET_UNAVAILABLE`, `AUTH_CREDENTIAL_UNAVAILABLE` | `Secrets.Get` named an undeclared secret, or `Credentials.User(name)` found no `E2E_USER_<NAME>_USERNAME` or `_PASSWORD`; or a provider returned less than 6 code points | Declare it under `secrets`, set both variables, or fix the provider |
| `AUTHENTICATION_FAILED` | The agent concluded sign-in failed inside the app (test, exit 1). `AUTH_CREDENTIAL_INVALID` is the blocked counterpart: a configured credential the app rejects (exit 2) | Sign in by hand with the same account and fix the app or the account |
| `SESSION_UNAVAILABLE`, `SESSION_CONTRACT`, `SESSION_MISMATCH`, `SESSION_EXPIRED`, `SESSION_INVALID` | A test restores a session no selected setup test saved, or a setup test saved one twice, undeclared, or not at all; the stored session does not match this run, target, engine, platform, or app; it is expired; or it failed authentication or is corrupt | Add or fix the `[E2ESetup]` test and run it with the tests that restore its sessions; do not change target, engine, or app between them (a session lasts one run); for `SESSION_INVALID` delete `.e2e/sessions/<run id>` |
| `REPLAY_STALE` | `cache.strict` is on and a committed recording no longer replays, or the cache holds the step's recording under another key (the message names the file and what changed) | Re-run once in `read-write` mode without `cache.strict` to re-record, commit the changed entry, delete the old file once nothing replays it |
| `AUTOMATION_UNSUPPORTED` | The step needs an action the agent's tools lack (a right-click on a device); blocked, exit 1 | Reach the result another way (a long press, a menu button), or run on a target that supports it |
| `BROWSER_INSTALL_FAILED`, `ENVIRONMENT_UNAVAILABLE` ("is not installed for Playwright") | The first-run browser download failed (exit 3), or the launch found no executable | Allow network for the first run, or `e2e install <names>` (`--with-deps` on bare Linux); unset `E2E_SKIP_BROWSER_INSTALL` |
| `INVALID_APP_URL`, `APP_UNREACHABLE` | `app.url` has userinfo, a query, a fragment, a non-http(s) scheme, or plain HTTP on a non-loopback host; or nothing answered at the URL | Use `https://` or a loopback host; start the app, point `targets[].app.url` at it, or give the target an `app.command` |
| `POLICY_DENIED` | A non-http(s) URL (`file:`, `view-source:`, `data:`), a read of a secure field's text, value, or attributes, or `ToHaveScreenshotAsync` when the engine cannot prove every secure field was masked | http(s) or `about:blank` only; assert the outcome, not the value; for a screenshot use an engine that reports its masked regions |
| `UNSUPPORTED_CAPABILITY`, `UNSUPPORTED_ARTIFACT` | A `Browser` member on the document engine, or an action the engine lacks; a `video` mode set on a target whose engine cannot record | Use `WebEngine` or drop the call; set `video` at the config root or in `E2E_VIDEO`, which skip such an engine |

A failed fill of a `Secret` never shows the value: the message reads
`[redacted]` and the Playwright error is dropped.

A replay miss is not a failure: the step runs live and records again.
`ActResult.Cache.Reason` says why: `no-entry`, `invalid-entry`,
`target-not-found` (the control's role or name changed), `target-ambiguous`,
`action-failed` or `action-uncertain` (the first recorded action threw, or may
have reached the app; a later action hands off instead), `truncated` (the
recording hit a limit: more than 50 actions, a typed value or URL over 4,096
characters or one holding a registered secret, or a control with no usable
description; split the step or pass the secret as a `Secret`), `wrong-context`
(another origin, path, or query), or `end-mismatch` (every action ran, but the
recorded route, a control that should have appeared or gone away, or a recorded
state did not come back, the outcome was already on screen before the replay,
or the replay raised an alert the recording never saw). Leftover data, a banner
that comes and goes, or a regression causes it. `Cache.ReplayedActions`,
`TotalActions`, and `Detail` (`at action 2 of 3, tap button "Apply": ...`) say
where it stopped.

Full reference: docs/reference/errors.mdx.

## Watch it happen

```bash
E2E_HEADLESS=0 dotnet test --filter ...                 # a visible browser
E2E_VIDEO=on dotnet test --filter ...                   # record every attempt
E2E_VIDEO=retain-on-failure dotnet test --filter ...    # keep the failures
```

`video` is `off` by default. Set it with `E2E_VIDEO` for one run (`e2e explore
--video` is the flag itself), or `video` at the config root, on a target, or in
a fixture's `Video` property: `off`, `on`, `retain-on-failure`,
`on-first-retry`, `on-all-retries`. The retry modes need NUnit `[Retry]`; xUnit
v3 has no retry. The web engine records with Playwright's screencast into
`.e2e/results/<result>/attempt-<n>/video/` (`video.webm`, then
`video-part<n>.webm` per later page); `new WebEngineOptions { Screencast = ... }`
sets the frame size and JPEG quality. `MobileEngine` writes `video/video.mp4`
(`MobileOptions.VideoTouches = false` hides the touch indicator; on a hosted
daemon such as Expo Simulators' the pass that draws it can outlast
`CleanupTimeout`). A browser provider that records (Kernel, Revyl) writes its
own file or gives a link instead. `retain-on-failure` deletes the recording of a
passed attempt.

`App.StartRecordingAsync` and `App.StopRecordingAsync` record one span into
`recordings/001-<name>.<ext>` beside `video/`. The engine has one recorder, so a
start fails with `UNSUPPORTED_CAPABILITY` while the attempt's `video` records.

A video masks nothing: secrets show. Keep `video` off unless you need it, and
do not share the files. A mode set on a target is required: an engine that
cannot record it (`DocumentEngine`, the MAUI DevFlow engine) fails the start
with `UNSUPPORTED_ARTIFACT`.

Full reference: docs/features/video.md.

## Tools

| Do | When |
| --- | --- |
| `E2E_HEADLESS=0 dotnet test --filter ...` | Watch the failing test in a visible browser |
| `"cache": { "mode": "off" }` | Rule out a stale replay, for one run, not every rerun. A failed run deletes the replay that ran into the failure and keeps the ones a check confirmed, so rerun with the cache on first. If the failure repeats after a kept replay and the `off` run passes, tighten the next check or wait after that goal so a stale replay fails it and is deleted |
| `"actionTimeout": 5000` | A wrong locator fails in 5 s instead of 30 s (`assertionTimeout` for `Expect`). Keep it above the slowest screen load |
| `E2E_VIDEO=retain-on-failure` | Watch the failed attempt |
| `App.StartRecordingAsync()`, then `App.StopRecordingAsync()` | One transition as a video; fails while the test's `video` records |
| `E2E_TRACE=on` | Keep a trace page for a passing attempt too |
| `CI=1 dotnet test` | Reproduce CI-only behavior (`read-only` cache) |
| `Browser.WaitForResponseAsync`, `Browser.WaitForRequestAsync` | Check what the app's API answered, or what the page sent |
| `E2E_DEBUG=1 dotnet test` | Phase timings, an agent step table, and each step's transcript |
| `E2E_AI_TRACE=1 dotnet test`, then `npx unbox-ai runs .e2e/ai-trace-<pid>.json` | What the model saw and called |

Full reference: docs/reference/environment.mdx.

## Timings and transcripts

`E2E_DEBUG=1` (or `true`) is upstream's `--debug` for a test run; a fixture's
`Debug` property overrides it. Each test writes to stderr when it ends a table
of phase timings, slowest first (`session.launch`, `test.body`,
`session.close`, `agent.observe`, `agent.model`, `agent.action`; `test.body`
holds the agent phases, so rows do not add up to the wall time), then one row
per agent step in execution order: total time, model, observe, and action time,
model calls, tokens in and out, the share served from the provider's prompt
cache, and cost (`-` when the provider does not report them; only an
OpenAI-compatible endpoint that sends `cost` in its usage, such as OpenRouter,
does).

```console
[e2e debug] agent steps (execution order, model openai/gpt-5)
  step                                        total  model  observe  action  calls  tokens in/out  cached  cost
  agent.act "increment the counter once"      2.3s   1.9s    180ms    95ms      2        3120/84       -     -
```

Under debug the transcript of an agent step is kept, redacted, as a `log`
artifact `transcript-<step id>.txt` in the attempt's artifact directory, listed
under the step in the report: `--- turn <n> ---`, `tool call: <name>(<arguments>)`
lines, results, and `[loop]` notes. A custom executor passes its own text to
`AttachTranscript`. Without debug it is dropped.

Full reference: docs/reference/environment.mdx.

## Model calls

`E2E_AI_TRACE=1` (or `true`) is upstream's `--ai-trace`; a fixture's `AiTrace`
property overrides it. Each test records every model round trip, and the test
process writes them to `ai-trace-<process id>.json` next to the results
directory every few seconds and on exit. Each test project runs in its own
process, so several projects write several files; delete old ones, a new
process does not clear them.

The file has the AI SDK devtools shape, `{ runs[], steps[] }`: one run is one
agent step (`<test title> · <api> "<label>"`), one step is one model call (an
`ActAsync` turn, an `AssertAsync` judgment, a repair round) with the prompt as
sent, tool schemas, response, usage, and error. Screenshots become byte counts,
and the recorder redacts the prompt, tool results, response, and errors with the
secrets the attempt knows. A step that replays from the cache makes no model
call and leaves nothing; pair it with `"cache": { "mode": "off" }` to capture
every call.

```console
npx unbox-ai .e2e/ai-trace-1234.json        # viewer: treemap, waterfall, diffed turns
npx unbox-ai runs .e2e/ai-trace-1234.json   # one line per agent step
```

Do not open the raw file in an agent's context: it repeats the prompt on every
turn and can be several megabytes. Add `.e2e/ai-trace-*.json` to `.gitignore`.

## Flaky tests

- A read (`TextContentAsync`, `CountAsync`) caught a value mid-update: use a
  matcher.
- Shared data: each test creates its records with run-unique names in the
  framework's setup and deletes them in the teardown, guarded so a partial
  setup touches nothing; with one app-wide state no test can own, run the tests
  one at a time. A test that passes with its class but fails alone by its
  filter depends on an earlier test: give it its own arrange steps, not a
  `[Serial]` group (topic `writing-tests`, "Each test owns its starting state
  and passes alone").
- App not ready: wait for the element you are about to use, not the previous
  page.
- An agent judgment asserts exact phrasing: judge the fact, and add an
  `Expect.That` beside it.
- Load timing: `[Retry]` masks it; a visible browser shows it.

## Is it the app?

A deterministic step that fails every run at the same place with the same code
is a product bug or a changed screen, not a flake. Reproduce it once in a
visible browser, then fix the app, or update the locator and the expectation
together. A blocked agent step (`AUTH_CREDENTIAL_UNAVAILABLE`,
`ENVIRONMENT_UNAVAILABLE`, `SEED_DATA_MISSING`) points at the environment: fix
that.

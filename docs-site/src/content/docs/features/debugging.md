---
title: Debugging a run
description: Read a failed run from its trace page and report.json, watch it happen, and see the agent's timings and model calls.
---

A failed test prints its error and the path to its trace page. This page ports upstream's `docs/debugging.mdx` and says what each artifact holds. Paths sit under the configured `output` directory; `.e2e` is the default. For the cause and fix of an error code, see [Common errors](/reference/errors/#common-errors).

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
own uses `AttachTurns`. What became of a step's recording is not recorded yet.
Text from the app is shown as code or escaped, and secrets are redacted. Add
`.e2e/results/` to `.gitignore`.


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
and `CloseAsync()` (see [Driving without a test runner](/docs/core/)).

Not in the port's report: serial groups (`run.serialGroups` is always empty),
`carried`, a step's `visionInput`, `visionDegraded`, and `visionOnly`, and the
model fields upstream measures (`peakTokensPerCall` reads 0). A judgment step
that failed before it read a screen has `observationRevision` `unrecorded`. See
`COMPATIBILITY.md` for the full list.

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


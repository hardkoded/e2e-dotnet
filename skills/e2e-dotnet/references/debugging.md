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
- Timings and model calls
- Flaky tests
- Is it the app?

## Read the failure

1. Open the trace page of the failed attempt, `.e2e/results/<result>/trace.md`
   ("The trace page"). `<result>` is the test class, the first words of the
   title, and a hash of both, such as
   `carttests-shop-carttests-checks-out-1a2b3c4d5e6f7a8b`.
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
  every edit). A passing `ActAsync` records its own replay checks; a failed
  run keeps every `ActAsync` whose checks passed and that a later wait or
  check confirmed, and reruns only the new, changed, failed, handed-off, or
  unconfirmed goals. A step with no valid replay checks is never saved. Give
  the command a timeout longer than the test: a killed run saves nothing.
- Do not rename the test, its class, a goal's instruction, its `Params`, or the
  agent's `context` once a goal passes: each is part of the cache key. Fixing a
  locator or an assertion keeps the recordings.
- Take `[Retry]` off while you iterate: outside `cache.strict`, a retry never
  replays.
- Once the test passes, put `actionTimeout` back and run it once with
  `E2E_NO_CACHE=1` to confirm the agent still reaches it without a recording.

Full reference: docs/features/caching.md, docs/reference/config.mdx ("Replay cache").

## The trace page

`trace` is `E2E_TRACE` for one run, or `trace` at the config root, on a target,
or in a fixture's `Trace` property: `off`, `on`, `retain-on-failure` (the
default), `on-first-retry`, `on-all-retries`. The retry modes record only a
retry of your test framework (`[Retry]` in NUnit and TUnit; xUnit v3 has none),
and the run warns when no retry will happen. A kept attempt writes `trace.md`
under `.e2e/results/<result>/` when its session is released, so you can read a
failure before the run ends. A `[Serial]` group of the NUnit, xUnit, or TUnit adapters writes no page; read `report.json`. Open the file;
there is no viewer. It holds the title and status, the error code and message,
`Expected:` / `Observed:`, `Asked for:`, `Waited:`, `Look at:` (the test line),
whether every attempt failed alike (a bug, not a flake), then `## Steps`: one
line per step with what it did, what an assertion read while it waited (one
value throughout means a wrong expectation or a broken app; changing values
mean a race), what the app logged, where the page went, the requests it made
(method, URL without query, status, time, and the start of a 4xx or 5xx body), the cache's decision
for an agent step, and how the screen changed (`unchanged` after an action
means no visible effect). Then `## App log`, `## Agent turns of step N`, and
`## Screen at failure` (also `attempt-<n>/screen-at-failure.txt`). Text from the
app is shown as code or escaped, and secrets are redacted. A kept attempt also
writes every console entry and uncaught error it kept (up to the stream limits), redacted, as one
JSON object per line in `attempt-<n>/logs/default.jsonl`, and
`logs/<name>.jsonl` for each context the test made; the `## App log` section
links them, and the report lists each as a `log` artifact. Add `.e2e/results/`
to `.gitignore`.

A retry is its own attempt: a flaky test reads `Passed after N failed attempts` with the last failure, or, when it failed none of its own attempts, `Its serial group passed on a retry; this test failed in none of its own attempts.`
A serial member that passed or skipped (not from a hook failure) does not show the error of the serial group attempt it belongs to.

Full reference: docs/features/debugging.md.

## For scripts: report.json

Every test process that starts a session writes `report.json` to the output
directory (schema `schema/report-v1.schema.json`, packed in the `E2E`
package), rewritten after each attempt:

```bash
jq '.run | {status, exitCode, errors}' .e2e/report.json
jq '.run.results[] | select(.status != "passed") | .attempts[-1]
    | {status, error, failure, steps: [.steps[] | select(.status != "passed") | {api, label, source, status, error}], artifacts}' .e2e/report.json
```

`run.exitCode` is the worst exit code of the results; `run.status` is `passed`,
`failed`, `interrupted`, `error`, or `blocked`. Not in the port's report: serial groups, `carried`, the
`vision*` step fields, and the model fields upstream measures.

Full reference: docs/features/debugging.md, docs/api/E2E.Reports/Report.md.

## Error codes

An `E2EException` has a `Code`; the usual cause and fix of each is in
docs/reference/errors.mdx ("Common errors"). The ones you meet most:

- `LOCATOR_NOT_FOUND`: read the accessible name on the screen at failure;
  `exact: false`, a `Regex`, `screen.FrameLocator` for an iframe, or
  `App.OpenAsync` first. For a string role name or a `Filter("text")` the
  message can end with `; did you mean "x"?`: up to three similar names.
- `LOCATOR_AMBIGUOUS`: a name, a container scope, `Filter(...)`, `First()`, or
  `Nth(i)`.
- `ACTION_FAILED` with `selectOption found no option` on web: check the
  requested label, value, or zero-based index against the loaded options. A
  string matches the label.
- `ASSERTION_FAILED`: compare with the actual text in the message; do not loosen
  the expectation to pass.
- `ASSERTION_INCONCLUSIVE`: reach the right screen first; make the statement
  concrete and visible.
- `STEP_TIMEOUT`, `STEP_BUDGET_EXHAUSTED`: split the goal, use on-screen
  wording; raise `maxSteps`, `maxModelCalls`, `StepTimeout`.
- `MODEL_UNAVAILABLE`, `MODEL_PROVIDER_FAILED`: configure the model or key the
  message names (an unset key variable is `MODEL_UNAVAILABLE`, a rejected key
  or a network failure `MODEL_PROVIDER_FAILED`); never rewrite tests to get around it.
- `REPLAY_STALE`: `cache.strict` is on and the recording no longer replays
  (its checks fail, its key changed, or it is invalid or unreadable); rerun
  once in `read-write` mode without `cache.strict`, commit the changed entry.
- `REPLAY_MISSING`: `cache.strict` is on and the step has no complete replayable
  recording (missing, `truncated`, or with a gap, including a read-only tool
  that threw or returned different or uncacheable output), the store can't be
  read, the screen gave no complete accessibility tree, or the executor sets
  `ExecutorCache.Off`. Do what the message says: record it in a `read-write`
  run without `cache.strict` and commit the new entry; if a read-write run saved
  nothing, check its cache detail for an incomplete accessibility tree or
  missing checks; rerun or re-record read-write when a read-only tool threw or
  changed output for good; rewrite a step with a `gap` or `truncated`
  recording; restore access to the store; run an `ExecutorCache.Off` executor
  without strict. If a step only checks the screen, use `Agent.AssertAsync` or
  a locator assertion instead.
- A replay miss outside `cache.strict` is not a failure: the step calls the model
  and records again; `ActResult.Cache.Reason` says why.

Full reference: docs/reference/errors.mdx.

## Watch it happen

```bash
E2E_HEADLESS=0 dotnet test --filter ...                 # a visible browser
E2E_VIDEO=retain-on-failure dotnet test --filter ...    # keep the failures
```

`video` is `off` by default: `E2E_VIDEO`, or `video` at the config root, on a
target, or in a fixture's `Video` property (`off`, `on`, `retain-on-failure`,
`on-first-retry`, `on-all-retries`). `Screen.StartRecordingAsync` and
`Screen.StopRecordingAsync` record one span. A video masks nothing: secrets show.
Automatic video starts without opening the app: on the web engine, the first page
`App.OpenAsync()` opens begins the recording, and the page after
`Context.Storage.ClearAsync()` starts a new segment.

`Screen.PauseAsync()` (upstream's `screen.pause()`) is a no-op in the port: no
runner sets a hold a pause could wait at, so it returns right away in a test
and in a program alike. Use `E2E_HEADLESS=0` and your test framework's
debugger to stop at a line.

Full reference: docs/features/video.md.

## Tools

| Do | When |
| --- | --- |
| `E2E_HEADLESS=0 dotnet test --filter ...` | Watch the failing test in a visible browser |
| `"cache": { "mode": "off" }` | Rule out a stale replay, for one run, not every rerun. A failed run deletes the replay that ran into the failure and keeps the ones a later check confirmed, so rerun with the cache on first. If the failure repeats after a kept replay and the `off` run passes, tighten the next check or wait after that goal so a stale replay fails it and is deleted |
| `"actionTimeout": 5000` | A wrong locator fails in 5 s instead of 30 s (`assertionTimeout` for `Expect`). Keep it above the slowest screen load |
| `E2E_VIDEO=retain-on-failure` | Watch the failed attempt |
| `Screen.StartRecordingAsync()`, then `Screen.StopRecordingAsync()` | One transition as a video; fails while the test's `video` records |
| `E2E_TRACE=on` | Keep a trace page for a passing attempt too |
| `CI=1 dotnet test` | Reproduce CI-only behavior (`read-only` cache) |
| `WebContext.WaitForResponseAsync`, `WebContext.WaitForRequestAsync` | Check what the app's API answered, or what the page sent |
| `WebContext.TrackRequestsAsync` | List every matching request the page made, with its outcome |
| `E2E_DEBUG=1 dotnet test` | Phase timings, including mobile waits, snapshots and swipes, plus agent step durations, model calls, cost and transcripts |
| `E2E_AI_TRACE=1 dotnet test`, then query `.e2e/ai-trace-<pid>.json` with `jq` | What the model saw and called (OTLP spans) |

Full reference: docs/reference/environment.mdx.

## Timings and model calls

`E2E_DEBUG=1` prints phase timings and an agent step table to stderr and keeps
each agent step's transcript (an ACP agent's transcript is saved as a `log`
artifact of the step; `E2E_TRACE=on` keeps the trace). `E2E_AI_TRACE=1` writes every model round trip to
`ai-trace-<pid>.json` next to the results directory as one line of OTLP JSON: an
attempt span, a span per step (`agent.act "<label>"`), and under it
`invoke_agent`, `step <n>`, `chat <model>`, and `execute_tool <tool>` spans.
A `chat` span's `gen_ai.response.id` is the provider's id for the response (not
from Bedrock, a coding agent, or a custom `IAgentModel`).
Query it with `jq` (list `.resourceSpans[].scopeSpans[].spans[]` by name and
`.status.code`, then read one `chat` span's `gen_ai.output.messages`), never raw
in your context. A failed attempt marks its attempt span with `status.code` 2
and `error.type` as the error code; a provider failure sets `error.type` to the
reply's HTTP status and `http.response.status_code`. Post it to an OTLP/HTTP
receiver such as Jaeger
(`http://localhost:4318/v1/traces`) to browse it. Add `.e2e/ai-trace-*.json` to
`.gitignore`. A trace that cannot be written is a `REPORT_WRITE_FAILED` run
error in `report.json`.

Full reference: docs/features/debugging.md.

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

A flaky test that failed none of its own attempts reads `Its serial group passed on a retry; this test failed in none of its own attempts.` on its trace page; a serial member that passed or skipped (not from a hook failure) does not show the error of the serial group attempt it belongs to.

## Is it the app?

A deterministic step that fails every run at the same place with the same code
is a product bug or a changed screen, not a flake. Reproduce it once in a
visible browser, then fix the app, or update the locator and the expectation
together. A blocked agent step (`AUTH_CREDENTIAL_UNAVAILABLE`,
`ENVIRONMENT_UNAVAILABLE`, `SEED_DATA_MISSING`) points at the environment: fix
that.

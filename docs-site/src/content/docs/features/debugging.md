---
title: Debugging a run
description: "Debug a failed e2e run in .NET: read the trace page and report.json, record video, and see agent step timings and model calls with debug and AI trace."
---

A failed test prints its error and the path to its trace page. Paths sit under the configured `output` directory; `.e2e` is the default. For the cause and fix of an error code, see [Common errors](/reference/errors/#common-errors).

## Traces

`trace` is `E2E_TRACE` for one run, or `trace` at the config root, on a target, or in a fixture's `Trace` property: `off`, `on`, `retain-on-failure` (the default), `on-first-retry`, `on-all-retries`. A kept attempt writes `.e2e/results/<result>/trace.md` when its session is released, beside the `attempt-<n>` directories, so you don't have to wait for a long run to end. A `[Serial]` group of the NUnit, xUnit, or TUnit adapters writes no page; read `report.json`. Open the file; there is no viewer. Add `.e2e/results/` to `.gitignore`.

A retry is its own attempt, and the page tells every attempt the test has had: a test that passed on a retry reads "Passed after N failed attempts" with the last failure (a test that failed none of its own attempts reads "Its serial group passed on a retry; this test failed in none of its own attempts."), and one that failed every attempt says whether they failed alike. The time and verdict come from the attempt that decided the outcome (`Outcome.Verdict`). A serial member that passed or skipped (not from a hook failure) does not show the error of the serial group attempt it belongs to.

The page holds, in order:

1. The title, file, status, duration, and `Ran on:` (browser, user agent, device).
2. The error code and message, then `Expected:`, `Observed: ... (1 match)`, `Asked for:`, `Waited:`, `Look at:` (the test line the failure unwound through), and `Also skipped:`.
3. `## Steps`: one line per step, such as `2. ✗ \`locator.tap\` \`getByRole("button", "Save")\` (108ms) — **TIMEOUT** — \`Tests/CheckoutTests.cs:42\``, with the model calls of an agent step, the hook it ran in (`in beforeEach`, `in afterEach`), and `, video 0:12` when a video is recorded. Under a step:
   - the node a locator action landed on, and `appeared after 340ms` when it was not there at once;
   - for an assertion or `WaitForAsync`, what it read while it waited (`expect gave up after 16 reads in 1.6s: text "0 remaining" (1 match) x16`). One value throughout means a wrong expectation, a broken app, or one slower than the timeout; changing values mean a race;
   - what the app logged meanwhile (`✗ uncaught error`, `⚠ console warning`);
   - on the web engine, the requests the app made while it ran, with their status and time (`✗ \`POST /api/save\` 500 (42ms)`), and under an error response the start of its body (`body: ...`). Consecutive identical requests fold into one line with `×N`;
   - where the page went (`↪ navigated to /login`, a new tab, a loaded frame). A navigation the test asked for is the step itself and is not listed;
   - for an agent step, the cache's decision (`cache: replayed 1 of 3 recorded actions, then the agent took over: ...`), the model the recording was made with, and the entry file;
   - how the screen changed since the step before (`screen: 2 changes since step 3`); `unchanged` after an action means it had no visible effect.
4. `## App log`, `## Agent turns of step N`, and `## Screen at failure`, when recorded. `App log` lists up to 50 lines, errors and warnings first. The web engine collects console output, uncaught exceptions, failed requests, and 4xx and 5xx responses; the mobile and document engines report none.

   A kept attempt also records, in `report.json` and on the step, each `fetch`, `xhr`, `document`, `eventsource`, `ping`, and `beacon` request with its timing, and the uncompressed body of a 4xx or 5xx response (text types, up to 64 KiB read, 1 KiB kept, 32 KiB per attempt). A 2xx or 3xx body is never captured. An attempt whose trace is not kept keeps the requests without their bodies. See [Network traces](/reference/security/#network-traces). `Screen at failure` gives the URL, viewport, node count, a screenshot (`attempt-<n>/screenshots/failure.png`), the nodes closest to what a failed locator asked for, and the screen as the agent reads it (also in `attempt-<n>/screen-at-failure.txt`). The look is taken the moment the test body fails, before teardown. A crashed page leaves the section out. A kept attempt also writes every console entry and uncaught error it kept (up to the [stream limits](/reference/context/#app-logs-and-errors)) as `attempt-<n>/logs/default.jsonl`, and `logs/<name>.jsonl` for each context the test made, linked under `## App log` ([App log files](/reference/config/#app-log-files)).
5. `## Also failed` (another error, such as from cleanup) and `## Evidence` (the video).

`Agent turns of step N` shows the last 12 turns of the step that ended the attempt, oldest first: tool calls, results, and the loop's `[loop]` notes. The built-in agent and any `ToolLoop.CreateToolLoopExecutor` executor record them; an executor of your own uses `AttachTurns`. Text from the app is shown as code or escaped, and secrets are redacted.

A failed locator or matcher also carries its facts on the exception, `E2EException.Details`: the locator, what it expected and observed, how many nodes matched, what it asked for, and how long it waited. The run writes one `trace.md` for a test from the report, which still names the earlier attempts; the page's steps are the verdict attempt (a flaky test's last failure). See [COMPATIBILITY.md](/compatibility/#trace-page).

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

`run.exitCode` is the worst exit code of the results: 1 for a failed test, or the category of an attempt error when worse (2 `configuration`, 3 `infrastructure`, 4 `internal`), and 130 for an interruption. A failed cleanup adds the category of its `cleanup` error, even when the test passed. `run.status` is `passed`, `failed`, `interrupted`, `error`, or `blocked`. `run.errors` holds run-level failures; `run.summary` counts `passed`, `failed`, `interrupted`, `flaky`, and `skipped`, which add up to `selected`.

A result's `source` (`{ file, line, column }`) is the line that declares the test, as is the `Source` of each test a `CollectedEvent` lists. xUnit v3 and TUnit give the line of the test's attribute (column 1). NUnit records no line, so it is the first line of the test method's body, from the assembly's portable PDB. When nothing names the line, a result takes the line of its first step, and `Source` is null.

The last attempt of each failed result holds `error` (code, message, source
line, assertion details), `failure` (screen and screenshot artifact ids, `url`,
locator candidates), `steps` (the calls that led to it: `events` for what a step
did, polled, where the app went, and the requests it made (`network`); agent steps add `cache`, recent turns,
an `observation` event per look, an `engine` event per action, and `model`
events; `observationTruncated: true` means a semantic observation was
incomplete), `appLog` (each line's `step` is the step's `index`), and
`artifacts` (size and `sha256`).

An agent step that called a model has a `model` block: `provider`, `model`,
`endpoint`, `adapterVersion`, `policyVersion`, `calls`, and token usage. A
judgment (`AssertAsync`, `WaitForAsync`, `ExtractAsync`) has `policyVersion`
`policy-0.3` and `adapterVersion` `e2e-dotnet/<version>`. A step an executor ran
(`ActAsync`) has `policyVersion` `<executor>/<version>` and `adapterVersion`
`executor/<executor>@<version>`. A judgment answered by a custom executor's own
model has `endpoint` `local` and `adapterVersion` `executor/<version>`.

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
`on-first-retry`, `on-all-retries`. The retry modes need NUnit or TUnit `[Retry]`; xUnit
v3 has no retry. When a mode records retries only and tests have none, the run
warns once, from the run fixture (`E2ERunFixture`), that they will record nothing. The web engine records with Playwright's screencast into
`.e2e/results/<result>/attempt-<n>/video/` (`001.webm`, then
`002.webm` per later page); `new WebEngineOptions { Screencast = ... }`
sets the frame size and JPEG quality. `MobileEngine` writes `video/001.mp4`
(the touch indicator is drawn only when `MobileOptions.VideoTouches` is `true`; on a hosted
daemon such as Expo Simulators' that pass can outlast
`CleanupTimeout`). A browser provider that records (Kernel, Revyl) writes its
own file or gives a link instead. `retain-on-failure` deletes the recording of a
passed attempt.

`Screen.PauseAsync()` (upstream's `screen.pause()`) is a no-op in the port: no
runner sets a hold a pause could wait at, so it returns right away in a test
and in a program alike. Use `E2E_HEADLESS=0` and your test framework's
debugger to stop at a line.

`Screen.StartRecordingAsync` and `Screen.StopRecordingAsync` record one span into
`recordings/001-<name>.<ext>` beside `video/`. The engine has one recorder, so a
start fails with `UNSUPPORTED_CAPABILITY` while the attempt's `video` records,
and with `INVALID_ARGUMENT` while another recording is running or its stop is
still finishing. A stop fails with `ACTION_FAILED` when nothing was shown while
recording.

A video masks nothing: secrets show. Keep `video` off unless you need it, and
do not share the files. A mode set on a target is required: an engine that
cannot record it (`DocumentEngine`, the MAUI DevFlow engine) fails the attempt
with `UNSUPPORTED_CAPABILITY` as its session opens.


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

On mobile, compare `mobile.wait.transition` and `mobile.wait.stability` with
`mobile.launch`, `mobile.snapshot`, `mobile.swipe` and other inputs
(`mobile.input`). The swipe count measures dispatched swipe commands.
`mobile.relocate` includes the snapshot used to find a control again, so
adding these rows would count some time twice.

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
process does not clear them. When the trace cannot be written, `report.json`
holds a `REPORT_WRITE_FAILED` run error and the run's status is `error`.

Each `chat` span carries `gen_ai.response.id`, the provider's id for that response,
so you can find the same call in the provider's logs. OpenAI-compatible, OpenAI
Responses, Anthropic and Google models record it when the provider sends one.
Bedrock, coding agents and a custom `IAgentModel` record none.

The file is [OpenTelemetry](https://opentelemetry.io) traces as one line of OTLP
JSON. Model calls use the
[GenAI semantic conventions](https://github.com/open-telemetry/semantic-conventions-genai).
Each test attempt that calls the model gets one trace. This is local only; the
port sends nothing.

| Span | Holds |
| --- | --- |
| `<test title>` | The attempt. Named agents add ` · as <agent>`. Retries add ` · attempt <n>`, starting at 2. |
| `agent.act "<label>"` and other agent steps | One step. |
| `invoke_agent <model>` | One agent loop (or one judgment), with its first prompt, final output, and total token usage. |
| `step <n>` | One round of a generation: a model call and the tools it asked for. |
| `chat <model>` | One model call with system instructions, input and output messages, tool definitions, token usage, finish reason, and provider metadata. |
| `execute_tool <tool>` | One tool the agent ran, with its arguments and result. |

Every span of a test carries `e2e.test.title`, `e2e.test.id`, `e2e.test.attempt`
(zero-based), and `e2e.target`. Spans of a step add `e2e.step.api` and
`e2e.step.label`. Screenshots become byte counts, and the recorder redacts
attribute names, JSON keys, and text with the secrets the attempt knows. If two
names become identical, it adds ` (2)` to the second so both values survive. A
step that replays from the cache makes no model call and leaves nothing; pair it
with `"cache": { "mode": "off" }` to capture every call.

A failed attempt marks its attempt span with `status.code` 2, `error.type` as
the error code, and the first redacted line of its message. A provider failure
sets `error.type` to the reply's HTTP status and `http.response.status_code` on
the `chat`, `step <n>`, and `invoke_agent` spans.

To list spans in order and read one model response, set `SPAN_ID` to the ID of a
`chat` span from the first command.

```console
jq -r '[.resourceSpans[].scopeSpans[].spans[]] | sort_by(.startTimeUnixNano | tonumber)[] | [.spanId, .name, (.status.code // 0)] | @tsv' .e2e/ai-trace-1234.json
jq -r --arg id "$SPAN_ID" '.resourceSpans[].scopeSpans[].spans[] | select(.spanId == $id) | .attributes[] | select(.key == "gen_ai.output.messages") | .value.stringValue' .e2e/ai-trace-1234.json
```

To load the trace into a viewer such as Jaeger, post the file to its OTLP/HTTP
JSON receiver.

```console
curl -X POST -H 'Content-Type: application/json' \
  --data-binary @.e2e/ai-trace-1234.json http://localhost:4318/v1/traces
```

Do not open the raw file in an agent's context: it repeats the prompt on every
turn and can be several megabytes. Query it with `jq`. Add `.e2e/ai-trace-*.json` to `.gitignore`.

## Flaky tests

A test that fails and then passes on a retry is marked `flaky`. It can pass the job while still being unreliable.

To reproduce a flake locally, run the test several times in a row:

```bash
for i in 1 2 3 4 5; do dotnet test --filter "FullyQualifiedName~Checkout" || break; done
```

If the test has `ActAsync` steps and you want the model to run on every pass instead of replaying the first one, set `"cache": { "mode": "off" }` in `e2e.config.json`. `E2E_VIDEO=on` records every pass, so you can compare a failing run with a passing one; copy a result out before the next run overwrites it. In CI, `"video": "on-first-retry"` records retried attempts without recording first runs that pass.

[GitHub Actions job summaries](/integrations/github/) point here when a test is flaky.

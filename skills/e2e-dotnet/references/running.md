# Running tests

A `Full reference: <page>.` line names a page of the docs site: read it only
when you need an option, matcher, or code this file does not show. See
SKILL.md for where those pages live.

## Contents

- Commands
- The replay cache
- Output
- Microsoft.Testing.Platform
- Exit codes
- Continuous integration
- Test filters

## Commands

Tests run with the .NET test runner. The `e2e` tool holds the rest:

```bash
dotnet test                                          # run every test
dotnet test --filter "FullyQualifiedName~BillingTests"  # one class
dotnet test --filter "TestCategory!=RealModel"       # skip tests that call a model
e2e guide [topic]                                    # print this skill; topics: agent, bug-bash, debugging,
                                                     # explore, mcp, running, setup, writing-tests,
                                                     # writing-tests-nunit, writing-tests-xunit
e2e login|logout|models [provider]                   # subscription logins
e2e install [chromium ...] [--with-deps]             # download browsers (topic setup)
e2e mcp                                              # MCP server for a coding agent (topic mcp)
e2e doctor [--check-model] [--json]                  # can explore and mcp start: runtime, config, engine setup, models
e2e explore [goal] [options]                         # explore the app toward a goal (topic explore)
e2e cache ls|clear|stats                             # inspect or empty the replay cache
```

- Selection, retries, and parallelism are the test framework's: `--filter`,
  NUnit `[Retry]`, `[Category]`, `[Parallelizable(ParallelScope.Fixtures)]`, or
  xUnit v3 traits. There is no `e2e run`, `e2e list`, or `e2e feedback`;
  `e2e init` only scaffolds (topic `setup`). The first attempt replays the
  cache; a retry replays only under `cache.strict` and otherwise calls the model
  for every agent step (SKILL.md, "Rerunning a test while you fix it").
- NUnit shares one fixture instance among its tests, so a class with
  `ParallelScope.Children` or `All` fails at setup unless it also has
  `[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]`.
- `E2E_UPDATE_SNAPSHOTS=1` rewrites the stored screenshots
  `ToHaveScreenshotAsync` finds missing or different. `E2E_IGNORE_SNAPSHOTS=1`
  (or `"ignoreSnapshots": true` in the config) passes every
  `ToHaveScreenshotAsync` without comparing and writes nothing, for a machine
  with no stored screenshots of its own. `E2E_HEADLESS=0` (or
  `WebEngineOptions { Headless = false }`) shows the browser.
- The `e2e explore` flags `--trace`, `--video`, `--debug`, and `--ai-trace` are
  `E2E_TRACE`, `E2E_VIDEO`, `E2E_DEBUG=1`, and `E2E_AI_TRACE=1` for a test run
  (`E2E_VIDEO=on dotnet test`, or `<EnvironmentVariables>` in `.runsettings`).
  `trace` is `retain-on-failure` by default; `E2E_TRACE=on` also writes
  `trace.md` for a passing attempt. The retry modes need NUnit `[Retry]`.
  `E2E_DEBUG` output shows with `--logger "console;verbosity=detailed"` (MTP:
  `--output Detailed`). See topic `debugging`.

Full reference: docs/reference/cli.mdx.

## The replay cache

Entries are `*.replay.yaml` files under `cache.dir` (`.e2e/cache/`). `e2e cache ls`, `stats`, and
`clear` manage them; `E2E_NO_CACHE=1` runs with the cache off. Topic `agent`
explains what is recorded.

With `cache.strict`, `ActAsync` never calls the model: a recording whose
replay checks hold replays; one that no longer replays (its checks fail, its
key changed, or it is invalid or unreadable) fails (`REPLAY_STALE`), and a
step with no complete replayable recording (none, a `gap` or `truncated` one,
or no complete accessibility tree) fails (`REPLAY_MISSING`). A step that was
never saved because it had no valid checks also fails with `REPLAY_MISSING`;
if a read-write run saved nothing, check its cache
detail for an incomplete accessibility tree or missing checks. `AssertAsync`,
`WaitForAsync`, and `ExtractAsync` still call the model. `cache.strict` with
the cache `off` is `INVALID_CONFIG`. Secret values never enter entries. The
key, upgrades, and re-recording: docs/reference/config.mdx, "Cache keys" and
"Strict mode".

Full reference: docs/features/caching.md, docs/reference/config.mdx ("Replay cache"), docs/reference/environment.mdx.

## Output

`.e2e/` is generated output: read it, never edit it. It holds `report.json` and
`results/<result>/` with its `trace.md` and an `attempt-<n>/` per attempt
(screenshots, videos, `--debug` transcripts).

- The port writes no `junit.xml` of its own: use the test runner's reporters.
  VSTest (NUnit and xUnit v3): `dotnet test --logger "trx;LogFileName=e2e.trx"`
  (`JunitXml.TestLogger` adds `--logger "junit"`). MTP (TUnit):
  `dotnet test --report-trx --report-trx-filename e2e.trx`.
- With the default `trace` mode, a failed, timed-out, interrupted, or flaky
  attempt gets `trace.md`: every step, the cache's decisions, the app's log,
  and the screen at failure. Read it first (topic `debugging`).
- `report.json` is for scripts (`jq`), not for reading: every result of the
  test process, passing ones included, written again after each attempt, so a
  run that stops early leaves the attempts so far. Processes that share an
  output directory overwrite one another's report.
- A step's `model` block says what answered it: a judgment has `policyVersion`
  `policy-0.3` and `adapterVersion` `e2e-dotnet/<version>`; an `ActAsync` step
  has `<executor>/<version>` and `executor/<executor>@<version>`.
- `run.git` holds the checkout's `commit`, and its `branch` and `dirty` when
  git says. `run.ci` is present in CI mode: `provider` (`github-actions`,
  `gitlab`, `circleci`, `buildkite`; an open set), `runId` (the jobs of one CI
  run share it), `attempt` (GitHub Actions; a rerun of failed jobs raises it),
  `job`, `url`, and `pullRequest`. It is `{}` on a CI the port does not know.
  Secrets are redacted from `git.branch`, `ci.job`, and `ci.url`.
- A reporter's `OnEvent` gets `RunStartedEvent` with `Runner`, `Environment`,
  `Git`, and `Ci` as the report has them, and an `AttemptStartedEvent` and
  `AttemptFinishedEvent` around each ordinary attempt (serial members report
  through `SerialGroupEvent`). A `RunEvent` survives `System.Text.Json` with
  its default options, `type` naming the fact, so it can be written out as is.
- What a test writes to `Console.Out` or `Console.Error` while a reporter
  listens reaches `OnEvent` as `OutputEvent` (`Stream`, `Text`, and the `Pair`
  that names the test), redacted; the test framework still gets the text as
  written. `TestContext.Out`, `ITestOutputHelper` and loggers are not told.
- What a reporter or a test filter prints is redacted and told as `OutputEvent`
  with no `Target`; `e2e explore` shows it under `stdout | runner`. An
  interactive reporter's own prints are written as they are. This holds for
  what a reporter's timer or task prints after the run too. What
  `ExploreOptions.OnEvent` prints is not redacted.
- A result's `source` is the line that declares the test, as is the `Source`
  (`File`, `Line`, `Column`) of each test a `CollectedEvent` lists. xUnit v3
  and TUnit give the line of the test's attribute (column 1). NUnit records no
  line, so it is the first line of the test method's body, from the assembly's
  portable PDB. When nothing names the line, a result takes the line of its
  first step, and `Source` is null.
- A `NoticeEvent` has `Level` (`Info` or `Warning`), `Source` (such as
  `ServiceNoticeSource(Name)`, `FilterNoticeSource(Name)`,
  `PrepareNoticeSource(Target)`, `WorkerNoticeSource(Target)` or
  `RunNoticeSource`), and a `Message` without that name or a `warning:` label
  in front. Read those, not the text.
- An `IArtifactStore` gets `StoredArtifact.File`, the finished file's path:
  stream it. `Bytes` is deprecated (read lazily; removed no earlier than April
  1, 2027). Each `PutAsync` or `PutLinkAsync` call has 5 minutes; then its
  `CancellationToken` is cancelled and the record has no `Ref`.

Full reference: docs/features/caching.md, docs/features/video.md.

## Microsoft.Testing.Platform

NUnit and xUnit v3 run on VSTest; TUnit runs on Microsoft.Testing.Platform. The
`--filter`, logger, and TRX options differ: docs/testing-frameworks/index.mdx.

## Exit codes

`dotnet test` exits 0 when every test passed or was skipped, and 1 otherwise.
`run.exitCode` in `report.json` is finer and follows the error category of a
failed test:

| Code | Meaning |
| ---: | --- |
| 0 | Every test passed or was skipped |
| 1 | A test failed or timed out |
| 2 | Configuration error, such as a blocked agent step that lacks a credential |
| 3 | Engine, app process, model provider, or cleanup failure |
| 4 | Internal runner error |
| 130 | Any attempt of the run was interrupted by the user |

The highest code present wins. Exit 2 is deterministic: never retry it. Only
exit 3 is worth a job-level retry.

- A failed test whose retry was interrupted keeps `failed`; the run exits 130.
  A failed cleanup adds its code (usually 3). The `e2e` commands' own exit
  codes: docs/reference/cli.mdx.

Full reference: docs/reference/errors.mdx, docs/reference/cli.mdx, docs/docs/doctor.mdx.

## Continuous integration

CI mode is on when `CI` is set (not `0` or `false`): the replay cache is
`read-only` unless the config sets a mode, and `[Only]` fails with
`ONLY_IN_CI`. Nothing retries on its own; use NUnit `[Retry]`.

- `e2e init --yes --ci github-actions` (or `--ci gitlab`) writes a pipeline with
  a job per platform the targets run on; a job that runs one target sets
  `E2E_TARGET`. It leaves existing pipeline files alone.
- Install the browser in its own step (`e2e install --with-deps chromium`) so
  the download stays out of the launch timeout, and set
  `E2E_SKIP_BROWSER_INSTALL=1` on the test step.
- For Electron on Linux CI, run `xvfb-run --auto-servernum dotnet test`. Leave
  Chromium's frame rate limit on. The engine handles mouse input in hidden
  windows.
- Start the app with a `server()` service or a pipeline step (topic `setup`), pass the provider's API key
  from the CI secrets, and commit `.e2e/cache/` so recorded steps replay with
  no model call. Subscriptions are for local runs.
- Upload `.e2e/report.json` and `.e2e/results/` so a test that passed on retry
  keeps its evidence.

Full reference: docs/integrations/github.mdx, docs/integrations/gitlab.mdx, docs/coding-agents.mdx.

## Test filters

`E2E_LAST_FAILED=1` reruns what the last run did not pass, or every test it selected when it reported `UNHANDLED_REJECTION`.
`E2E_SINCE_LAST_RUN=1` (or the `SinceLastRun` fixture property) is the local
loop after each edit: with nothing changed since the last run with the flag,
only the tests that have not passed yet run; after any file change every test
runs again, and no filter is called. Run once without it before you finish.
Not with `ChangedSince` (`INVALID_CONFIG`); outside a git repository it is
`SINCE_LAST_RUN_UNAVAILABLE`. Overriding `Filters`
and `ChangedSince` on the run fixture skips tests a pull request cannot affect.
Details: docs/docs/test-filters.mdx.

Full reference: docs/docs/test-filters.mdx, docs/docs/decision-models.mdx, docs/reference/agent.mdx ("Decision executor").

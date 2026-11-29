# Running tests

A `Full reference: <path>.` line names a docs page: read
`docs-site/src/content/docs/<path>` in the repository, or the same page on the
published docs site.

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

- Selection, retries, and parallelism are the test framework's: `--filter`
  (by name, class, or category), NUnit `[Retry]`, `[Category]`, and
  `[Parallelizable(ParallelScope.Fixtures)]`, or xUnit v3 traits. There is no
  `e2e run`, `e2e list`, or `e2e feedback`. `e2e init` only scaffolds (topic
  `setup`).
- The first attempt replays the cache; a retry replays only under
  `cache.strict` and otherwise runs every agent step live (SKILL.md,
  "Rerunning a test while you fix it").
- NUnit shares one fixture instance among its tests, so a test class with
  `ParallelScope.Children` or `All` fails at setup unless it also has
  `[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]`.
- `E2E_UPDATE_SNAPSHOTS=1` rewrites the stored screenshots
  `ToHaveScreenshotAsync` finds missing or different, and the assertion passes.
- To watch a run, set `E2E_HEADLESS=0`, or pass
  `new WebEngineOptions { Headless = false }` in `CreateEngine()`.
- The flags `--trace`, `--video`, `--debug`, and `--ai-trace` of `e2e explore`
  are `E2E_TRACE`, `E2E_VIDEO`, `E2E_DEBUG=1`, and `E2E_AI_TRACE=1` for a test
  run, for example `E2E_VIDEO=on dotnet test`, or `<EnvironmentVariables>` in a
  `.runsettings` file. `trace` is `retain-on-failure` by default: every attempt
  that does not pass writes `.e2e/results/<result>/trace.md`; `E2E_TRACE=on`
  writes one for a passing attempt too, `off` none. The retry modes
  (`on-first-retry`, `on-all-retries`) need NUnit `[Retry]`. `E2E_DEBUG` prints
  phase timings and the agent step table to stderr when a test ends: read it
  with `--logger "console;verbosity=detailed"` (MTP: `--output Detailed`). See
  topic `debugging`.
- `e2e explore --output <dir>` overrides the config's `output` (default `.e2e`).
  It must be inside the project root, not the root itself (`INVALID_CONFIG`).

Full reference: reference/cli.mdx.

## The replay cache

Entries live under `cache.dir` (`.e2e/cache/` by default), one file per key,
relative to the config file. `E2E_CACHE_DIR` replaces `cache.dir`, so
worktrees can share one directory. `E2E_NO_CACHE=1` (upstream's `--no-cache`)
runs with the cache `off` whatever the config says, in CI too: each step calls
the model, and nothing is recorded or evicted. Use it to evaluate a new model,
or for the one live run after a test passes. `E2E_CACHE_DIR_OVERRIDE` is
upstream's `--cache-dir` for one run (.NET-only name; the flag itself is
`e2e cache --cache-dir`). `e2e cache ls` lists entries, `stats` sums them,
`clear` deletes them (files the runner never wrote stay). The modes are
`read-write`, `read-only`, and `off`. Topic `agent` explains what is recorded.

- `cache.strict` fails a step whose committed recording no longer replays
  (`REPLAY_STALE`) instead of handing it to the agent. A step never recorded (a
  new or edited instruction or params) and a retry still run live. To re-record,
  run `read-write` with `cache.strict` off, commit the changed entry, and delete
  the old file once nothing replays it. A custom `IStepCache` is not checked
  this way.
- Secret values never enter cache entries: a secret an act received in
  `Params` that shows in a control's name, text, value, placeholder, or test id
  is stored as `<secret:name>`.
- An entry's file name is the SHA-256 of a key that holds the cache format, the
  replay policy version, the test, the target, the engine's name and contract
  version, the app's identity, the normalized instruction, its params, which
  repeat of the same call it is, and the agent (its name and a hash of its
  redacted `context`). Another agent, or a changed `context`, records again.
  The engine's package version is not in the key. This port has no `projectId`,
  `app.identity`, or `environment`, so those parts are constants. An entry also
  records the parts of the key outside the step (`keyedBy`), which
  `cache.strict` reads to say what changed.
- Upgrading from a version before this key invalidates every recording: it sits
  under a file name no run derives. Re-record in a `read-write` run without
  `cache.strict`, commit the new entries, and delete the old files. Under
  `cache.strict`, a step whose only recording is an old one runs live; it does
  not fail as `REPLAY_STALE`.

Full reference: features/caching.md, reference/environment.mdx.

## Output

`.e2e/` is generated output: read it, never edit it. It holds `report.json` and
`results/<result>/` with its `trace.md` and an `attempt-<n>/` per attempt
(screenshots, videos, `--debug` transcripts).

- The port writes no `junit.xml` of its own. Use the test runner's reporters.
  On VSTest (NUnit and xUnit v3 by default):
  `dotnet test --logger "trx;LogFileName=e2e.trx"` (add the
  `JunitXml.TestLogger` package for `--logger "junit"`). On MTP (TUnit always):
  `dotnet test --report-trx --report-trx-filename e2e.trx`.
  `--results-directory <dir>` picks where the `.trx` goes.
- With the default `trace` mode, a failed, timed-out, interrupted, or flaky
  attempt gets `trace.md`: every step, the cache's decisions, the app's log,
  and the screen at failure. Read it first (topic `debugging`).
- `report.json` is for scripts (`jq`), not for reading: every result of the
  test process, passing ones included, written again after each attempt, so a
  run that stops early leaves the attempts so far. Processes that share an
  output directory overwrite one another's report.

Full reference: features/caching.md, features/video.md.

## Microsoft.Testing.Platform

MTP is the runner TUnit uses. NUnit and xUnit v3 can run on it too. The VSTest
`--logger` and `--filter` options do not exist on MTP: use
`--report-trx --report-trx-filename e2e.trx` for a TRX file, `--output Detailed`
for detailed console output, and, to pick a test, NUnit's same `--filter`, xUnit
v3's `--filter-class "*.Class"` and `--filter-method`, or TUnit's
`--treenode-filter`.

- Turn MTP on for `dotnet test` (.NET 10 SDK or later) in a `global.json` next
  to the solution: `{ "test": { "runner": "Microsoft.Testing.Platform" } }`.
  It is all or nothing: a VSTest project under it fails with
  `All projects must use that test runner`. From .NET 11,
  `DOTNET_TEST_RUNNER=Microsoft.Testing.Platform` does the same for one run.
- NUnit needs `<OutputType>Exe</OutputType>`,
  `<EnableNUnitRunner>true</EnableNUnitRunner>`, and `NUnit3TestAdapter` 5.0 or
  later. xUnit v3 needs `xunit.v3` in place of `xunit.v3.mtp-off`. TUnit needs
  nothing more.
- NUnit and xUnit v3 need `Microsoft.Testing.Extensions.TrxReport` for
  `--report-trx`, at or above the `Microsoft.Testing.Platform` version the
  runner brings, or the run fails with a `TypeLoadException`.

Full reference: testing-frameworks/index.mdx.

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

- A test that failed and whose retry was interrupted keeps its `failed`
  verdict, and the run still exits 130. Under the NUnit and xUnit adapters, a
  cancellation (`OperationCanceledException` or `TaskCanceledException`) while
  the runner's token is cancelled is an interrupt; one while the token is not
  cancelled (an HTTP timeout) is a failure.
- An attempt marked `cleanup: "failed"` adds its cleanup error's code, usually
  3, even when the test passed.
- The `e2e` tool exits 0 on success and 1 on an error or an unknown command.
  `e2e guide` exits 2 on an unknown topic; `e2e mcp` and `e2e explore` exit 2 on
  a bad flag. `e2e explore` exits 0 when it reported no issue, 1 when it
  reported one, 3 for an engine or model provider failure, and 130 when
  interrupted. `e2e doctor` exits 0 when no check failed (`warn`, `skip`, and
  `unknown` never fail), 2 when one did, and 130 when interrupted.

Full reference: reference/errors.mdx, reference/cli.mdx, docs/doctor.mdx.

## Continuous integration

CI mode is on when `CI` is set (not `0` or `false`): the replay cache is
`read-only` unless the config sets a mode, and `[Only]` fails with
`ONLY_IN_CI`. Nothing retries on its own; use NUnit `[Retry]` for that.

- `e2e init --yes --ci github-actions` (or `--ci gitlab`) writes a pipeline with
  a job per platform the targets run on. A job that runs one target sets
  `E2E_TARGET` to its name. It leaves existing pipeline files alone.
- Install the browser in its own step (`e2e install --with-deps chromium`, or
  the project's `playwright.ps1`), so the download stays out of the launch
  timeout, and set `E2E_SKIP_BROWSER_INSTALL=1` on the test step. Cache
  `~/.cache/ms-playwright` (the Linux path), keyed on the project files that
  pin the Playwright version.
- Let `app.command` start the app (topic `setup`), or start it before
  `dotnet test`.
- Pass the provider's API key from the CI secrets, and commit `.e2e/cache/` so
  recorded steps replay with no model call. Subscriptions are for local runs.
- Upload `.e2e/report.json` and `.e2e/results/` so a test that passed on retry
  keeps its evidence. The generated jobs also write `.e2e/junit.xml` with
  `JunitXml.TestLogger` (not for TUnit, nor for a project with central package
  versions, which init leaves unchanged).

Full reference: integrations/github.mdx, integrations/gitlab.mdx, coding-agents.mdx.

## Test filters

- `E2E_LAST_FAILED=1` (or `true`), or `protected virtual bool LastFailed` on
  the run fixture, reruns only the tests the last run did not pass; the rest
  skip with `did not fail in the last run`. No previous `report.json` is
  `NO_LAST_RUN`. The evidence of the failed attempt stays: the rerun files its
  attempts under `results/<test>/rerun-<n>/`.
- Filters leave out the tests a pull request cannot affect. Give the run fixture
  (`E2ERunFixture`) a `Filters` override, and optionally `ChangedSince`
  (unset: `E2E_CHANGED_SINCE`, for example
  `E2E_CHANGED_SINCE=origin/main dotnet test`). NUnit: a `[SetUpFixture]`
  outside any namespace. xUnit v3: derive it (not sealed) and register it with
  `[assembly: AssemblyFixture(typeof(...))]`. TUnit: a public derived class with
  a public parameterless constructor, nothing to register. With no base ref no
  filter runs.
- `Filter.DecisionFilter(new DecisionFilterOptions { Model = ... })` from
  `E2E.Decision` asks a decision model that answers `boolean` questions. It runs
  every test on a change to the config, an `e2e.config.*` file, or a lockfile,
  or when the diff is over 60 kB. `ModelId` (a string) is refused at config load
  as `INVALID_CONFIG`.
- A test's `File` is a guess from the layout (`<TypeName>.cs` in folders that
  follow the namespace): it is wrong when a class lives in a file of another
  name or shares a file.

Full reference: docs/test-filters.mdx, docs/decision-models.mdx.

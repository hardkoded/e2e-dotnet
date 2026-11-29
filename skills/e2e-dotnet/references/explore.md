# Exploring without a test

## Contents

- What a run does
- Run one
- The command
- Budgets
- The verdict
- Reading the result
- Your config applies
- Check other screen sizes
- Explore a change
- Writing a good goal
- When it does not fit

`e2e explore` and `Explore.ExploreAsync` run the agent against the app with a
goal instead of a test: see what it can do with an app before tests exist,
hunt for regressions on a branch, or find what is worth turning into a test.
It needs an `e2e.config.json` with a target and an agent that holds a model,
nothing else. The command runs from the project directory; the library call
runs from code.

The target's platform picks the engine. A `web` target (the default) runs in
Chromium. An `ios` or `android` target with `app.bundleId` or `app.appPath` runs
on a simulator or emulator through `MobileEngine`: it needs Node 22.12 or newer
and a booted device, and `E2E_MOBILE_DEVICE` names one (see
[mobile.md](mobile.md)). With `E2E_MOBILE_PROVIDER=limrun` it leases a hosted
Limrun device when the exploration starts (set `LIMRUN_API_KEY`) and releases it
when the exploration ends, also after a failure or Ctrl+C (exit 130), within the
config's `cleanupTimeout`. A release that fails or outlives that budget does not
replace the outcome: it joins it (`CLEANUP_TIMEOUT` for one that outlived the
budget, `ENGINE_FAILURE` for a plain exception), the status is `Failed`, the exit
code is the verdict's combined with 3 (precedence 130, 4, 3, 2, 1, 0), and the
findings stay. `ExploreOutcome.Error` is the failure only when the run had no
error of its own. With
`E2E_MOBILE_PROVIDER=devflow` it attaches to the MAUI app you launched. `e2e explore` supplies the
device engine; a library caller of `Explore.ExploreAsync` with an `ios` or
`android` target must set `ExploreOptions.Engine`. A `windows` target with `app.appPath` (the
executable to launch) or `app.bundleId` (the process name of a running app) runs
on `WinAppEngine` through Windows UI Automation, on Windows only, and needs an
unlocked desktop for keys and clicks (see [windows.md](windows.md)); a library
caller with a `windows` target sets `ExploreOptions.Engine` to a `WinAppEngine`.

```bash
e2e explore   # goal: "Explore the app and find bugs"
e2e explore "Explore checkout like a first-time buyer and report anything off"
e2e explore --target web --max-steps 4 --headed
e2e explore --changed-since origin/main   # explore what the branch changed
```

## What a run does

1. Opens the app: the target's URL, or on a device the pinned app, launched
   fresh. Explore installs no build, so a local device target needs
   `app.bundleId`; an `appPath` alone leaves nothing to launch.
2. Plans one step: a structured model call (`ExtractAsync`) reads the goal,
   the steps and findings so far, and the current screen, and answers with a
   title and a concrete charter for one flow, or decides the goal is covered.
3. Runs the charter as an `ActAsync` step with the agent's project tools plus
   `report_finding`. The agent reports each defect the moment it has
   evidence: title, `issue` or `warning`, severity 1 to 5, expected, actual,
   reproduction steps. The run adds the path, the observation revision, and a redacted screenshot.
4. Repeats until the planner finishes, the step limit, the clock, or three
   failed or blocked steps in a row that reported nothing; then asks for a
   closing assessment.

A failed step does not end the run: it is recorded, and only reported issues
fail the verdict. A run whose charters were all blocked stays blocked. A step
that hits its action or time budget ended at its limit and counts as neither.

## Run one

```csharp
var outcome = await Explore.ExploreAsync(new ExploreOptions
{
    Goal = "Explore checkout like a first-time buyer and report anything off",
    MaxSteps = 4,
    OnProgress = progress => Console.WriteLine(progress),
});

foreach (var finding in outcome.Explore.Findings)
{
    Console.WriteLine($"{finding.Kind} {finding.Severity}: {finding.Title} ({finding.Path})");
}
```

`ExploreAsync` finds the nearest `e2e.config.json` from `Cwd` (or reads
`ConfigPath`), drives a `WebEngine` unless `Engine` names another, and runs
as the config's `default` agent, or the one `Agent` names. An unknown agent
or target, a goal over 2000 characters, a budget out of range, and an agent
with no model throw before anything starts. `Agents` gives agents in code,
by name, over the config's: a model of your own or a project tool is set
there, since `e2e.config.json` names only a provider and a model id.

## The command

| Flag | Default | Effect |
| --- | --- | --- |
| `[goal]` | `Explore the app and find bugs` | One quoted sentence: the area and the posture. |
| `--config <path>` | the nearest `e2e.config.json` | The config file. |
| `--target <id>` | the config's target | The target to explore. |
| `--agent <name>` | `default` | Build the explorer from another configured agent (`agents.<name>`). |
| `--changed-since <ref>` | none | Explore what the branch changed since the merge base of the ref and HEAD. The planner reads the commit messages and the committed diff, and plans charters for the screens the change can affect. Only a defect the change can cause is an `issue`; one elsewhere is a `warning`. With no goal, the goal becomes `Explore what this change affects and find bugs in it`, and the planner may skip a change no user can see, such as docs or tests only. That run ends `skipped` and passes. In CI it needs the base in the checkout (`fetch-depth: 0`), and a clean working tree for the skip. An empty ref, one starting with `-`, or one git cannot measure from exits 2 (`INVALID_CHANGED_SINCE`). `ExploreOptions.ChangedSince` is the same. |
| `--max-steps <n>` | 8 (1 to 100) | Exploration steps at most. |
| `--timeout <ms>` | 600000 (180000 to 7200000) | Wall clock; the last minute is for the assessment. |
| `--headed` | off | Show the browser while the agent explores. |
| `--output <dir>` | `output` in the config, else `.e2e` | The output directory: finding screenshots and trace pages are kept in `results/` under it. It follows the config's `output` rules (inside the project, not the root, apart from the cache). An `--output` outside the project root, or the root itself, is `INVALID_CONFIG`; to keep reports elsewhere, copy them after the run. |
| `--debug` | off | Print the phase timings and the agent step table to stderr. `E2E_DEBUG=1` does the same. |
| `--ai-trace` | off | Record every model call to `ai-trace-<process id>.json` next to the results directory (`.e2e/`), for `npx unbox-ai`. `E2E_AI_TRACE=1` does the same. |
| `--trace [mode]` | the config's `trace`, else `retain-on-failure` | Which attempts keep a trace page, `<output>/<result>/trace.md`. A bare flag is `on`. `E2E_TRACE` sets it too. |
| `--video [mode]` | the config's `video`, else `off` | Which attempts record a video, when the engine can. A bare flag is `on`. `E2E_VIDEO` sets it too. |

A flag out of range exits 2 and names the range. `--session` and `--reporter`
exit 2: the command has no way to run the setup test that saves a session, and the reporters come from the config's `reporters`, which
`e2e explore` runs as `e2e run` does. The modes of `--trace`
and `--video` are `off`, `on`, `retain-on-failure`, `on-first-retry`, and
`on-all-retries`; a value that is not one exits 2. `--trace` and `--video` take
the next word as the mode, so write `--video=on "Explore checkout"` or put the
goal first. An exploration is one attempt, so a retry mode keeps nothing, and a
notice says to pass `--trace on` or `--video on`. The exploration's own verdict, the
issues its findings tell, gets no trace page. Videos mask nothing: they can show
a password the explorer filled. `ExploreOptions` has the same four as `Trace`,
`Video`, `Debug`, and `AiTrace`. `e2e mcp` takes none of them: its sessions
write no trace page.

Every `E2E_USER_<NAME>_USERNAME` and `E2E_USER_<NAME>_PASSWORD` pair in the
environment is an account the explorer can sign in with, named `<name>` in
lower case; a username with no password (or a short one) exits 2.

The terminal opens with the `RUN` header, then shows each step by its title
with its duration, actions, and findings, and each finding the moment it is
reported as `⚑ high issue  Title (/path)`. At the end a `Findings` section lists
every finding, issues first and the most severe first, each with where it was
seen, expected against actual, the steps that reach it, and its screenshot
path; then the `Assessment` and a summary with `Findings`, `Steps`, `AI`,
`Start at`, and `Duration`. Severity words: critical 5, high 4, medium 3,
low 2, trivial 1. The exit code is the verdict's: 0 when no issue was reported
(warnings do not count, and a change skipped by `--changed-since` passes), 1 for an issue or nothing explored, 2 for a
configuration or policy error, 3 for an engine, app, or model provider
failure, and 130 when interrupted. `.e2e/report.json` (in the output
directory, so `--output out` gives `out/report.json`) has the record under `run.explore`: the goal, the budgets, why the
run ended, the steps, and the findings. A finding's `artifactId` is the id of
the `screenshot` artifact of the attempt that holds its evidence.

## Budgets

| Budget | Default | Range | Option |
| --- | --- | --- | --- |
| Exploration steps | 8 | 1 to 100 | `MaxSteps` |
| Wall clock | 10 minutes | 3 minutes to 2 hours | `Timeout` |
| Actions and model calls per step | 40 each, unless the agent sets `maxSteps` or `maxModelCalls` (a 25 it sets is kept) | 1 to 100 | config |

Start with the defaults. Increase the step or time budget when the result
shows the run stopped before the part of the flow you need. The last minute
is kept for the closing assessment. A run with time left after the main flows
returns to them with edge-case inputs, combined filters, reloads, and, with
more than one account configured and no session, another account. It finishes early only when
nothing new is reachable. The replay cache is off for the
exploration, and so are retries.

## The verdict

`ExploreOutcome.Status` and `ExitCode` follow the run's rules:

| Outcome | Status | Exit code |
| --- | --- | --- |
| Steps ran, no `issue` finding, and not every step was blocked | `Passed` | 0 |
| At least one `issue` finding | `Failed` | 1 |
| No step ran and nothing was found, unless the planner skipped the change | `Blocked` | 1 |
| With `--changed-since`, the planner skipped a change no user can see | `Passed` | 0 |
| Every step was blocked, with no `issue` finding | `Blocked` | 1, 2, or 3, from the first blocker |
| An engine, app, or model provider error ended the run | `Failed` | 3 |
| The exploration passed, but closing it failed (the engine's finish hook, such as a device lease that was not released, or its `CLEANUP_TIMEOUT`) | `Failed` | 3 (or the verdict's code when that is higher) |

An `issue` is a functional defect and fails the run. A `warning` is cosmetic
and does not. `ExploreOutcome.Error` is the `E2EException` that ended the
run, or null for a pass.

## Reading the result

`ExploreOutcome.Explore` is the record: the goal, the budgets, why the run
ended (`Finished`, `Skipped`, `StepLimit`, `Time`, `Stuck`, `Aborted`), the
change it planned from in `Change` (`Base`, the merge base, and `Files`, how
many files changed; set only with `--changed-since`), the closing
assessment in `Summary`, the `Steps` with their status (`Passed`, `Failed`,
`Blocked`, `Exhausted`), and the `Findings`. A step carries `ErrorCode` only
when it did not pass. A finding carries `Step`, `Path`, `ObservationRevision`, and
`ArtifactId` only when known. `ObservationRevision` is the revision (`b<n>`) of
the capture the finding tool took when it reported the finding (its own capture,
as upstream, so no agent step records the same value). `ArtifactId` is the id of the report artifact that holds
the evidence screenshot, a file that lands under
`.e2e/results/<result>/attempt-1/screenshots/` (`Output` changes the output
directory they are under). The exploration is a test of the virtual file `explore`, so
`<result>` starts with `explore-` and the goal's words, as
`explore-the-checkout-flow-1a2b3c4d5e6f7a8b`. A finding keeps its screenshot after a secret fill too; the screenshot masks secure fields only.

`OnProgress` receives each moment as it happens: `Started`, `Planning`,
`StepStarted`, `FindingReported`, `StepFinished`, and `Finished`. A reporter
sees the same moments as `ExploreEvent` in `Reporter.OnEvent`.

Turn a finding into a test: its `Reproduction` steps are the `ActAsync`
instructions or `Screen` actions, and `Expected` is the assertion.

## Your config applies

The agent's `system` and `context` carry over to the explorer, and so do the
project tools of `AgentOptions.Tools`. An `E2E.Acp` executor (`AcpExecutor.ClaudeCode()`, `AcpExecutor.Codex()`) explores itself and
needs no model. A custom `Executor` without `Extend` is replaced by the
built-in agent for the run, with a notice (`Notice`), and needs a model on
the entry or the executor, or the run throws `MODEL_UNAVAILABLE` before it
starts. A project tool may not be named `report_finding`, nor any other name
the harness adds (see the agent reference).

`Credentials` gives the accounts the explorer can sign in with, by name (read
one with `Credentials.User`). The planner knows the account names and
usernames, and the agent fills each password with `type_secret` by the
secret `<name>.password`; the password never reaches a model. Give only the
accounts the exploration needs. Without credentials, the agent signs in with
made-up ones.

## Check other screen sizes

When the target's engine can resize the viewport (the web engine can), a goal
can ask for layouts at other widths:

```bash
e2e explore 'Check the pricing page at desktop, tablet, and phone widths for broken layouts'
```

The agent resizes with its `resize_viewport` tool.

## Explore a change

Add `--changed-since <ref>` to explore what the branch changed. The planner
reads the commit messages and the committed diff since the merge base with the
ref, and spends its steps on the screens the change can affect.

```bash
e2e explore --changed-since origin/main
```

```csharp
var outcome = await Explore.ExploreAsync(new ExploreOptions { ChangedSince = "origin/main", MaxSteps = 4 });
```

Only a defect the change can cause is an `issue`. A defect elsewhere in the app
is a `warning` and does not fail the run.

With no goal, the goal is `Explore what this change affects and find bugs in
it`. The planner can then skip a change no user can see, such as docs or tests
only: the run ends `Skipped` and passes, and the markdown report's headline
reads `nothing to explore`. It skips only when it read the whole change on a
clean working tree. A large diff, a binary file, an uncommitted file, or a goal
you wrote rules a skip out. The branch's own commit messages and code can sway
the call. To tell a skip from a clean exploration, read `Explore.Ended`.

What the model reads: the commit messages, the changed files' names, and the
committed patches since the base, cut to fit its context (under 16 KiB with
the fence). A file no commit changed, such as one CI wrote, and a committed
file's later local edits go by name only, never read. Secret values the config
gives as strings, and runs of 8 or more of their characters, are redacted. A
secret a provider returns, and a secret committed to the repository that the
config does not name, reach the model. The change rides in the context of the
planner and the explorer, never in a step's title, the report, or a trace page.

In CI, run it in its own job on `pull_request` with `fetch-depth: 0`, so the
base branch is in the checkout; without it the run fails with
`INVALID_CHANGED_SINCE`. Keep the working tree clean after install and build,
or the run is never skipped: ignore `.e2e/` and build output. Never run it on
`pull_request_target`: that run holds your secrets, and the model reads the diff
and commit messages a fork wrote.

## Writing a good goal

Name the flow and the user's goal, for example, "Explore checkout as a
first-time buyer and check that totals match the cart." Include boundaries
when needed, such as "stop before placing the order." Without a goal,
`Explore.DefaultGoal` is used (`Explore the app and find bugs`). A secret
value the goal spells out is redacted before it reaches a title, a file name,
the record, or a model.

## When it does not fit

Findings are the model's claims plus evidence, not verified reproductions:
read `Actual` against the screenshot before filing a bug. The command has no
`--session`, so an exploration starts signed out. From code, set
`ExploreOptions.Session` to the name of a session you restored into the engine
you pass: the planner and the explorer are told the app starts signed in. Its record is the outcome, what the command
prints, and `run.explore` in `report.json`. A whole-app
bug hunt is many of these runs at once, then a repro test for each finding
(topic `bug-bash`).

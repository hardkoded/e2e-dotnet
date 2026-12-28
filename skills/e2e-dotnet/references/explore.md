# Exploring without a test

A `Full reference: <page>.` line names a page of the docs site: read it only
when you need an option, matcher, or code this file does not show. See
SKILL.md for where those pages live.

`e2e explore` and `Explore.ExploreAsync` run the agent against the app with a
goal instead of a test: see what it can do with an app before tests exist,
hunt for regressions on a branch, or find what is worth turning into a test. It
needs an `e2e.config.json` with a target and an agent that holds a model,
nothing else. With no config, the command runs the `e2e init` wizard first in a
terminal; without one (an agent's shell, CI) it fails with `CONFIG_NOT_FOUND`,
so run `e2e init --yes` first. The command runs from the project directory; the library call
runs from code.

The error names a config found one level down, or in `apps/` or `packages/`, and how to
reach it.

```bash
e2e explore   # goal: "Explore the app and find bugs"
e2e explore "Explore checkout like a first-time buyer and report anything off"
e2e explore --target web --max-steps 4 --headed
e2e explore "Hunt for broken forms" --video
e2e explore --changed-since origin/main   # explore what the branch changed
```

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

The target's platform picks the engine: `web` (default), or `ios`, `android`, and
`windows` through their engines ([mobile.md](mobile.md), [windows.md](windows.md)).
A library caller with a device target must set `ExploreOptions.Engine`,
`ExploreOptions.EngineHandle` or `ExploreOptions.EngineDefinition`; a hosted
device release that fails joins the outcome (docs/docs/explore.mdx, "Flags and
devices in detail").

## What a run does

It opens the app (on a device, the pinned app launched fresh: a local device
target needs `app.bundleId`). A structured model call plans one flow as a
charter, or decides the goal is covered. The charter runs as an `ActAsync` step
with the agent's project tools plus `report_finding` (title, `issue` or
`warning`, severity 1 to 5, expected, actual, reproduction steps). This repeats
until the planner finishes, the step limit, the clock, or three failed or
blocked steps in a row that reported nothing. A failed step does not end the
run: only reported issues fail the verdict.

## Run one

`Explore.ExploreAsync(new ExploreOptions { Goal = ..., MaxSteps = 4 })` returns
an `ExploreOutcome`; read `outcome.Explore.Findings`, `outcome.Report`, and
`outcome.ReportPath`. `OnEvent` hears its run events, `run-finished` last. It finds the nearest
`e2e.config.json` from `Cwd` (or reads `ConfigPath`), drives `WebEngine.Create()`
for a `web` target unless `Engine`, `EngineHandle` or `EngineDefinition` names another, and runs as the config's `default` agent, or the
one `Agent` names. An unknown agent or target, a goal over 2000 characters, a
budget out of range, and an agent with no model throw before anything starts.
One exploration runs at a time in a process: a second call, or one from a
running test or suite hook, throws `RUNNER_BUSY`. Await each in turn.
`Notice` hears what is decided before the run starts, such as the target and
agent chosen; without it those lines arrive as `NoticeEvent`s of the run, as the
retry-mode warnings always do.
Set a model of your own or a project tool through `Agents`, in code:
`e2e.config.json` names only a provider and a model id.

## The command

`e2e explore [goal]` (default `Explore the app and find bugs`) takes `--config`,
`--target`, `--agent` (default `agents.default`), `--max-steps`, `--timeout`,
`--changed-since`, `--headed`, `--output`, `--debug`, `--ai-trace`, `--trace`,
and `--video`. A flag out of range exits 2 and names the range; `--session` and
`--reporter` exit 2.

- `--trace` and `--video` take the next word as the mode; videos mask nothing.
  `--output <dir>` must be inside the project root. Each
  `E2E_USER_<NAME>_USERNAME` / `_PASSWORD` pair is an account the explorer can
  sign in with (docs/docs/explore.mdx, "Flags and devices in detail").

## Budgets

Defaults: 8 exploration steps (`MaxSteps`) and 10 minutes (`Timeout`). Raise
them when the result shows the run stopped early. The replay cache and retries
are off (docs/docs/explore.mdx, "Exploration budgets").

## The verdict

Exit 0 passes, 1 means at least one `issue` (or a blocked run), 3 an engine,
app, or provider error. An `issue` is a functional defect; a `warning` is
cosmetic (docs/docs/explore.mdx, "The verdict and exit codes").

## Reading the result

`ExploreOutcome.Explore` (`run.explore` in `report.json`) holds the goal, why
the run ended, `Summary`, `Steps`, and `Findings`; a finding's `ArtifactId` is
its screenshot (docs/docs/explore.mdx, "Reading the result in detail").

Turn a finding into a test: its `Reproduction` steps are the `ActAsync`
instructions or `Screen` actions, and `Expected` is the assertion.

## Your config applies

The agent's `system`, `context`, tools, and `Credentials` carry over to the
explorer; a custom `Executor` without `Extend` is replaced by the built-in
agent (docs/docs/explore.mdx, "Your config applies"). To keep findings the
team already dismissed out of a run, list them in an agent's `context` and
explore as that agent with `--agent`: see "Leave out findings you already
reviewed" in docs/docs/explore.mdx.

## Check other screen sizes

Where the engine can resize the viewport (the web engine can), a goal can ask
for layouts at other widths; the agent uses `resize_viewport`.

## Explore a change

`--changed-since <ref>` (or `ExploreOptions.ChangedSince`) explores what the
branch changed since the merge base of the ref and HEAD. The planner reads the
commit messages and the committed diff, and plans charters for the screens the
change can affect. Only a defect the change can cause is an `issue`; one
elsewhere is a `warning`.

- With no goal, the planner may skip a change no user can see; read
  `Explore.Ended`. A bad ref exits 2. In CI use `fetch-depth: 0`, never
  `pull_request_target` (docs/docs/explore.mdx, "Change exploration rules").

## Writing a good goal

Name the flow and the user's goal, with boundaries when needed ("stop before
placing the order"). A secret value the goal spells out is redacted before it
reaches a title, a file name, the record, or a model.

## When it does not fit

Findings are the model's claims plus evidence, not verified reproductions: read
`Actual` against the screenshot before filing a bug. The command has no
`--session`, so an exploration starts signed out. From code, set
`ExploreOptions.Session` to the name of a session you restored into the engine
you pass: the planner and the explorer are told the app starts signed in. A
whole-app bug hunt is many of these runs at once, then a repro test for each
finding (topic `bug-bash`).

Full reference: docs/docs/explore.mdx.

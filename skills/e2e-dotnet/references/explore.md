# Exploring without a test

A `Full reference: <page>.` line names a page of the docs site: read it only
when you need an option, matcher, or code this file does not show. See
SKILL.md for where those pages live.

`e2e explore` and `Explore.ExploreAsync` run the agent against the app with a
goal instead of a test: see what it can do with an app before tests exist,
hunt for regressions on a branch, or find what is worth turning into a test. It
needs an `e2e.config.json` with a target and an agent that holds a model,
nothing else. The command runs from the project directory; the library call
runs from code.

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

The target's platform picks the engine: `web` (default) runs in Chromium; `ios`
and `android` run through `MobileEngine` on a booted device (`E2E_MOBILE_DEVICE`,
see [mobile.md](mobile.md)); `windows` runs on `WinAppEngine`, on Windows only
(see [windows.md](windows.md)). `e2e explore` supplies the device engine; a
library caller with one of those targets must set `ExploreOptions.Engine`.
`E2E_MOBILE_PROVIDER=limrun` leases a hosted device at the start and releases it
at the end, also after a failure or Ctrl+C, within `cleanupTimeout`. A release
that fails or outlives that budget joins the outcome (`CLEANUP_TIMEOUT` or
`ENGINE_FAILURE`): the status is `Failed`, the exit code is the verdict's
combined with 3 (precedence 130, 4, 3, 2, 1, 0), and the findings stay.

## What a run does

It opens the app (the target's URL, or on a device the pinned app, launched
fresh: explore installs no build, so a local device target needs
`app.bundleId`; an `appPath` alone leaves nothing to launch). A structured
model call (`ExtractAsync`) plans one flow as a charter, or decides the goal is
covered. The charter runs as an `ActAsync` step with the agent's project tools
plus `report_finding` (title, `issue` or `warning`, severity 1 to 5, expected,
actual, reproduction steps). This repeats until the planner finishes, the step
limit, the clock, or three failed or blocked steps in a row that reported
nothing; then it asks for a closing assessment. A failed step does not end the
run: only reported issues fail the verdict. A run whose charters were all
blocked and reported no `issue` stays blocked. A step that hits its action or time budget counts as
neither.

## Run one

`Explore.ExploreAsync(new ExploreOptions { Goal = ..., MaxSteps = 4 })` returns
an `ExploreOutcome`; read `outcome.Explore.Findings`. It finds the nearest
`e2e.config.json` from `Cwd` (or reads `ConfigPath`), drives a `WebEngine`
unless `Engine` names another, and runs as the config's `default` agent, or the
one `Agent` names. An unknown agent or target, a goal over 2000 characters, a
budget out of range, and an agent with no model throw before anything starts.
Set a model of your own or a project tool through `Agents`, in code:
`e2e.config.json` names only a provider and a model id.

Full reference: docs/reference/runner.mdx, docs/api/E2E/ExploreOptions.md.

## The command

`e2e explore [goal]` (default `Explore the app and find bugs`) takes `--config`,
`--target`, `--agent` (default `agents.default`), `--max-steps`, `--timeout`,
`--changed-since`, `--headed`, `--output`, `--debug`, `--ai-trace`, `--trace`,
and `--video`. A flag out of range exits 2 and names the range; `--session` and
`--reporter` exit 2.

- `--trace` and `--video` take the next word as the mode, so write
  `--video=on "Explore checkout"` or put the goal first. The exploration is one
  attempt, so a retry mode records nothing: pass `--trace on`. Videos mask
  nothing: they can show a password the explorer filled. `e2e mcp` takes none
  of these flags.
- `--output <dir>` must be inside the project root, not the root itself
  (`INVALID_CONFIG`); to keep reports elsewhere, copy them after the run.
- Every `E2E_USER_<NAME>_USERNAME` and `E2E_USER_<NAME>_PASSWORD` pair in the
  environment is an account the explorer can sign in with, named `<name>` in
  lower case; a username with no password (or a short one) exits 2.

Full reference: docs/reference/cli.mdx.

## Budgets

Defaults: 8 exploration steps (1 to 100), 10 minutes (3 minutes to 2 hours;
`MaxSteps`, `Timeout`), and 40 actions and 40 model calls per step, not the
agent default of 25, unless the agent sets `maxSteps` or `maxModelCalls` (a 25
it sets is kept). Raise the step or time budget when the result shows the run
stopped before the part of the flow you need. A run with time left returns to
the main flows with edge-case inputs, combined filters, reloads, and another
account. The replay cache is off for the exploration, and so are retries.

## The verdict

Exit 0 (`Passed`): steps ran, no `issue` was reported, and not every step was
blocked; warnings do not count. Exit 1 (`Failed`): at least one `issue`. A run
with no step, or with every step blocked and no `issue`, is `Blocked` and exits 1, 2, or 3 from the
first blocker. Exit 3 (`Failed`): an engine, app, or model provider error, or a
passed run whose closing failed (a device lease not released); the verdict's
code wins when higher. 130 is interrupted. With `--changed-since`, a change the
planner skipped passes with 0. An `issue` is a functional defect; a `warning` is
cosmetic. `ExploreOutcome.Error` is the `E2EException` that ended the run, or
null for a pass.

Full reference: docs/reference/cli.mdx, docs/reference/runner.mdx.

## Reading the result

`ExploreOutcome.Explore` (also `run.explore` in `report.json` of the output directory, `.e2e` by default) holds the
goal, the budgets, why the run ended (`Finished`, `Skipped`, `StepLimit`,
`Time`, `Stuck`, `Aborted`), `Change`, the assessment in `Summary`, the `Steps`,
and the `Findings`. A finding's `ArtifactId` is its screenshot artifact, under
`results/explore-<goal words>-<id>/attempt-1/screenshots/` of the output
directory (`.e2e`, or `--output`); the screenshot
masks secure fields only. The terminal lists each finding as it is reported,
then a `Findings` section (issues first, most severe first) and the
`Assessment`.

Turn a finding into a test: its `Reproduction` steps are the `ActAsync`
instructions or `Screen` actions, and `Expected` is the assertion.

Full reference: docs/reference/runner.mdx, docs/api/E2E/ReportExplore.md.

## Your config applies

The agent's `system`, `context`, and the project tools of `AgentOptions.Tools`
carry over to the explorer. An `E2E.Acp` executor (`AcpExecutor.ClaudeCode()`, `AcpExecutor.Codex()`) explores itself and
needs no model. A custom `Executor` without `Extend` is replaced by the built-in
agent for the run, with a notice (`Notice`), and needs a model on the entry or
the executor, or the run throws `MODEL_UNAVAILABLE`. A project tool may not be
named `report_finding`, nor any other name the harness adds (see the agent
reference). `Credentials` gives the accounts the explorer can sign in with: the
planner knows names and usernames, and the agent fills each password with
`type_secret` by the secret `<name>.password`; the password never reaches a
model. Give only the accounts the exploration needs. Without credentials, the
agent signs in with made-up ones.

## Check other screen sizes

Where the engine can resize the viewport (the web engine can), a goal can ask
for layouts at other widths; the agent uses `resize_viewport`.

## Explore a change

`--changed-since <ref>` (or `ExploreOptions.ChangedSince`) explores what the
branch changed since the merge base of the ref and HEAD. The planner reads the
commit messages and the committed diff, and plans charters for the screens the
change can affect. Only a defect the change can cause is an `issue`; one
elsewhere is a `warning`.

- With no goal, the planner may skip a change no user can see (docs or tests
  only): the run ends `Skipped` and passes. It skips only when it read the whole
  change on a clean working tree; a large diff, a binary file, an uncommitted
  file, or a goal you wrote rules a skip out. Read `Explore.Ended` to tell a
  skip from a clean exploration.
- An empty ref, one starting with `-`, or one git cannot measure from exits 2
  (`INVALID_CHANGED_SINCE`).
- Secret values the config gives as strings are redacted from the diff the model
  reads; a secret a provider returns, and one committed to the repository that
  the config does not name, reach the model.
- In CI, run it in its own job on `pull_request` with `fetch-depth: 0`, so the
  base branch is in the checkout; without it the run fails with
  `INVALID_CHANGED_SINCE`. Keep the working tree clean after install and build
  (ignore `.e2e/` and build output), or the run is never skipped. Never run it
  on `pull_request_target`: that run holds your secrets, and the model reads the
  diff and commit messages a fork wrote.

Full reference: docs/docs/explore.mdx.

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

Full reference: docs/docs/explore.mdx#bug-bashes.

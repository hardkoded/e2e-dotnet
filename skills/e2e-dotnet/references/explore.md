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

Defaults: 8 exploration steps (`MaxSteps`) and 10 minutes (`Timeout`). Raise
them when the result shows the run stopped early. The replay cache and retries
are off (docs/docs/explore.mdx, "Exploration budgets").

## The verdict

Exit 0 passes, 1 means at least one `issue` (or a blocked run), 3 an engine,
app, or provider error. An `issue` is a functional defect; a `warning` is
cosmetic (docs/docs/explore.mdx, "The verdict and exit codes").

Full reference: docs/reference/cli.mdx, docs/reference/runner.mdx.

## Reading the result

`ExploreOutcome.Explore` (`run.explore` in `report.json`) holds the goal, why
the run ended, `Summary`, `Steps`, and `Findings`; a finding's `ArtifactId` is
its screenshot (docs/docs/explore.mdx, "Reading the result in detail").

Turn a finding into a test: its `Reproduction` steps are the `ActAsync`
instructions or `Screen` actions, and `Expected` is the assertion.

Full reference: docs/reference/runner.mdx, docs/api/E2E/ReportExplore.md.

## Your config applies

The agent's `system`, `context`, tools, and `Credentials` carry over to the
explorer; a custom `Executor` without `Extend` is replaced by the built-in
agent (docs/docs/explore.mdx, "Your config applies").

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
  `Explore.Ended` to tell a skip from a clean run. A bad ref exits 2
  (`INVALID_CHANGED_SINCE`). In CI use `fetch-depth: 0`, and never
  `pull_request_target` (docs/docs/explore.mdx, "Change exploration rules").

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

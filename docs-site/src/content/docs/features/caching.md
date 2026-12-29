---
title: Caching and self-healing
description: "Learn how the e2e replay cache records a passing agent step and its replay checks, replays it without a model call, heals when the screen changes, and shows up on the trace page."
sidebar:
  label: "Caching & self-healing"
---

## Cache mode

`cache.mode` is `off`, `read-only`, or `read-write`. Unset, it is `read-write` locally and `read-only` when `CI` is set. With `cache.strict`, `ActAsync` never calls a model: it replays its recording when its replay checks hold, or fails. A recording that no longer matches fails with `REPLAY_STALE`, and a step with no recording that replays whole fails with `REPLAY_MISSING`. Under `cache.strict`, retries replay too, and the run never writes the cache. `cache.strict` with `cache.mode` `off` is `INVALID_CONFIG`; `E2E_NO_CACHE=1` still overrides a config that sets it. `cache.dir` resolves against the config file's directory. `E2E_CACHE_DIR` replaces it, so checkouts and worktrees of one project can share a replay cache without editing the config; the mode stays as configured. `E2E_CACHE_DIR_OVERRIDE` is upstream's `--cache-dir` for one run and wins over both (.NET-only name; the flag itself is on `e2e cache`). `E2E_NO_CACHE=1` (or `true`) is upstream's `--no-cache`: for that run the cache is `off` whatever the config says, in CI too and beside a `cache.store`, so each step still runs and calls the model instead of replaying cached actions, and nothing is recorded or evicted. Use it to evaluate a new model, or to run a test once without a recording after it passes. A replay cache of your own (upstream's `cache.store`, an `IStepCache`) replaces the file store: it is code, so set it with `E2EConfig.WithCacheStore(store)`, not in `e2e.config.json`. An `IStepCache` has `Writable` (upstream's `CacheStore.writable`: false when the store never writes or deletes), `Read`, `Delete`, and `Write`. `Read` returns a `CacheLookup`: the stored `Entry`, or no entry and a `Reason`, `no-entry` for a key the store does not hold and `invalid-entry` for one it cannot decode (with `Detail` saying what is wrong). A lookup also says whether a person `Edited` the recording and whether a writer lock is left on it (`Locked`). e2e validates each entry before it replays; a step whose entry fails that check calls the model, and under `cache.strict` `ActAsync` fails with `REPLAY_STALE` instead. `Write` returns the entry's size in bytes, or `null` when it did not write (upstream's `{ bytes } | undefined`); a confirmed recording whose `Write` returns `null` is reported as not written, not saved. A store whose `Write` throws reports the error in the step's cache detail. A store written against the older `void Write` and with no `Writable` no longer compiles: add `Writable`, and return the bytes or `null` from `Write`. A store has no directory, so it ignores `E2E_CACHE_DIR`, and CI does not turn an unset mode into `read-only` (the store states its own trust). The file store (`FileStepCache`) takes upstream's `maxBytes` and `writable` as `new FileStepCache(directory, maxBytes, writable)`: an entry over the byte cap (at most 1 MiB, `FileStepCache.MaxCacheWireBytes`) is not written and reads as invalid, and a store that is not writable never writes or deletes (its `Write` returns `null`). Parallel runs can share the directory: a writer takes a hard-link lock on the key, so a second writer of the same key reports its recording as not written instead of tearing the file.

A step with no valid replay checks, or whose checks were all true before the step, records nothing (`no-change`), and so does a step whose only change is inside a frame from another site: the agent's observation leaves that frame out, so such a step calls the model on every run. e2e also leaves the step uncached when the engine can't confirm an action took effect, or when an unexpected alert appeared, even when the agent finishes it successfully. A step that isn't saved calls the model on the next run.

A cache entry belongs to one test, instruction, set of params, and agent. Each of these changes causes a miss: renaming the test or its class, changing the instruction or an ordinary param, running with another configured agent, changing the agent's `context` or a test's `[AgentContext]` (a secret in it enters the key as its name only), or switching to another engine. Changing the model doesn't cause a miss.

A recording follows the app to another port or host that shares its `appIdentity` and `environment`. An agent `navigate` to a full URL on the app is recorded without the origin, as its path, query, and fragment, so the step replays on the origin the app runs on then. Re-record older entries to pick this up.

To replay a local recording on a preview host, give a host launched with `Launch.LaunchAsync` the same `LaunchOptions.AppIdentity` as the local one, and set `LaunchApp.Environment` to `"test"` on the preview. If both runs share a cache, use `CacheMode.ReadOnly` on the preview so it can't overwrite or delete local recordings. `Environment` is `test`, `staging`, or `production`: any other value is `INVALID_CONFIG`.

## Assertion checks

`Agent.AssertAsync()` always reads the current screen. On a passing assertion,
the built-in judge can point to up to six elements whose text or checked
state proves the claim. e2e saves the checks in a recording with no actions.

For example, `await Agent.AssertAsync("the order total is $25")` can reuse a
check on the order summary. If the Pay button changes to $30 while the
summary still says $25, the judge needs to see that disagreement. e2e
therefore compares the whole observation as well as running the checks.
Even an unrelated text change triggers another model call and leaves the
existing recording untouched; delete the file to record a new baseline.

e2e calls the judge model for visual and exploratory assertions, assertions
with `Values.Unique` parameters, incomplete observations, and claims it can't
express with these checks. Custom executors don't reuse assertion recordings
and handle assertions on every run. Even
under `cache.strict`, an assertion that can't reuse its recording calls the
judge. Strict mode only requires `Agent.ActAsync` to replay without a model.

## When a recording is written

When the agent finishes an `ActAsync` step, it names up to six [replay checks](#replay-checks) that prove the step worked, such as a confirmation that appeared or a checkbox that is now checked. e2e tests them against the screen right away. Every check must pass, at least one must be new since the step reached the final screen, and no unexpected alert may have appeared. In `read-write` mode, the recording is saved when the test passes. A failed [`Expect.Soft`](/features/assertions/) assertion blocks saving (or evicts) earlier steps that were still unchecked when it failed. A step whose checks are missing, invalid, or don't prove its last action isn't saved and calls the model on every run.

If a test fails partway through, e2e still saves earlier steps that a later passing check confirmed, such as a locator assertion, `Locator.WaitForAsync()`, `Agent.AssertAsync`, or `Agent.WaitForAsync`, and evicts the broken replay. To keep setup steps while you debug a failing assertion, put a quick `Locator.WaitForAsync()` after setup. Cancelling a run leaves the cache untouched.

When recording, the built-in agent asks the model to read the result of its last action before calling `complete_step`, and to write `verify` from that result. A verdict sent in the same turn as its last action can still pass the step, but it cannot supply replay checks, so that step is not recorded.

## Replay checks

The agent can point to a node it observed and say what must be true. e2e checks that proposal against the screen before accepting the verdict. If it fails, the agent can inspect the screen again, correct the checks, or report failure. If the step succeeded without a result it can check reliably, it can omit `verify` and finish uncached. The `verify` checks are independent of the action target: a stable ID can identify where to click, but the result still has to match the checks.

The recording stores a locator that works across runs. Temporary node IDs stay out of the file. A `ReplayCheck` has these fields:

| Field | Meaning |
| --- | --- |
| `TestId`, `Role`, or `Text` | How to find the element. Use exactly one. |
| `Name` | Accessible name, only together with `Role`. Required for a `visible` role check. |
| `WithinTestId` | Test ID of a parent to search inside. |
| `WithinLabel` | Identifying text of that parent (requires `WithinTestId`). This protects results in rows whose IDs get reused. |
| `BeforeLabel` | The same row before its button changed (requires `WithinLabel`). Replay uses this label only to detect an outcome that already happened. |
| `Check` | `visible`, `hidden`, `checked`, `unchecked`, `exact`, `contains`, `pattern`, `value`, or `count`. On a `TestId` element that has text or a value, `visible` can't be the only outcome check. e2e writes only `exact`, `checked`, and `unchecked` in assertion recordings. |
| `Expected` | The text for `exact` and `contains`, a label with one numeric slot for `pattern`, the field value for `value`, or a whole number in quotes for `count`. |

```yaml title=".e2e/cache/cart-adds-an-item.3f9c2a1b7d40e5a6.replay.yaml (excerpt)"
verify:
  - role: status
    check: exact
    expected: 1 item

  - testId: cart-row
    withinTestId: cart-panel
    check: count
    expected: "1"

  - role: button
    name: Checkout
    withinTestId: cart-panel
    check: visible
```

A row button can change or disappear after a tap, even if you confirm in a dialog. When `Pay` becomes `Receipt`, replay checks the row title and other buttons before and after the change. If the row already shows `Paid` before the tap, replay stops even if the button still says `Pay`.

Use `pattern` for a changing number inside a label. The whole label must match, with one slot such as `Download {positive} Mbps` for a reading above zero or `Order #{integer}` for a new order number. Both slots accept thousands separators (`1,012`), and `{positive}` also accepts a decimal part (`1.234,56`). A new mobile screen title can follow that same integer pattern inside the same app. Use `exact` for a specific order or amount.

Use `exact` for a result message. A stable test ID can show either "Paid" or "Declined", and `contains` can match "Not paid". Use `contains` only alongside a positive result. A heading by itself can verify that you opened a named screen, but cannot establish that a payment succeeded.

A check that matches more than one element fails, except for `hidden` and `count`. Use `WithinTestId` for a count. Pair a disappearance or a count of zero with a positive change, such as a deletion confirmation. An empty screen alone cannot prove a deletion. A field value or checkbox state can verify the edit itself. If the step also submits the form, check the result of submitting it.

## What a recording holds

Each entry is a YAML file under `.e2e/cache/`, named after its test title with 16 characters of its key, like `billing-upgrades-the-plan.3f9c2a1b7d40e5a6.replay.yaml`. The `prompt` field shows the instruction you passed to `ActAsync` or `AssertAsync`, with placeholders such as `{label}` intact. It's there for review. To change the instruction, edit your test: changing `prompt` in the file marks it as edited but has no effect on replay.

Review the prompt and `verify` first. An assertion recording has no `steps`. An action recording also holds the `steps`, target descriptions, typed text, a short summary, and any route checks. A recording that stopped at a gap or is `truncated` is still written, with an empty `verify` list, as a record of what happened, but never replays. For a read-only [project tool](/features/project-tools/#cached-runs) call, it stores the tool's name, its input, and a hash of its output (not the output itself). Recordings never store system prompts, transcripts, screenshots, DOM trees, or the values of registered secrets. Secret fills store only the name.

Leave `metadata` and the checksum at the bottom unchanged. e2e uses them to find the recording, detect edits, and explain cache misses. For assertions, `metadata.evidence` identifies the screen the judge saw.

> **Warning:** Recordings include any text you type or put in the instruction unless e2e recognizes it as a secret. A generated credential can also appear in a check or summary. Review cache diffs before committing or sharing them.

### Review and edit recordings

You can edit `verify` and `steps` in a `.replay.yaml` file by hand, for example to tighten a check. The file's last line is a checksum of the recorded values, so changing any value marks the file as yours. Reformatting it, adding comments, and converting line endings do not. e2e still replays an edited recording but never overwrites or evicts it, even after it stops matching the app: until you fix it, the step calls the model on every run. Under `cache.strict`, a stale recording fails the step. Delete the file, or run `e2e cache clear`, to record it again.

If you save through an open editor while e2e replaces or evicts a recording, look for your edit in the hidden files next to it. Stop every run that writes to this cache before you restore or remove one.

| File | What it holds | What to do |
| --- | --- | --- |
| `.<filename>.<version>.previous` | The version e2e replaced. Copies accumulate until you clear the cache. | Recover your edits, then run `e2e cache clear`. |
| `.<filename>.replacing` | The recording a writer was replacing when it stopped. Replay still reads it when the main file is missing. | Restore its original name, or compare it with the newer recording and keep the one you want. |
| `.<16-character key prefix>.lock` | A leftover writer lock, which can contain a complete recording. It blocks writes for that step. | Recover any edits, then remove it to resume writes. |
| `<filename>.<version>.bak` | A backup from conflicting saves or an interrupted eviction. | Recover any edits, then remove it. |

The file store locks a key with a hard link, so `cache.dir` must be on a filesystem that supports hard links. If every step reports its recording as not written, point `E2E_CACHE_DIR` at a local disk.

## Commit the replay cache

`e2e init` adds `.e2e/cache/` to `.gitignore`. To share recordings with your team and CI, replace that line with these rules, which keep recovery copies, locks, and temporary files out of Git:

```gitignore
.e2e/cache/*
!.e2e/cache/*.replay.yaml
```

### Replace JSON recordings

Earlier releases wrote `.json` recordings, which no longer replay. Until you record again, those steps call the model, or fail under `cache.strict`. If you use `E2E.Acp` or `E2E.Decision`, upgrade them together with `E2E`: their earlier versions return no replay checks, so their steps pass but are never recorded.

1. Run your tests once in `read-write` mode with a model.
2. Commit the new `.replay.yaml` files.
3. Delete the old `.json` files. Don't use `e2e cache clear` for this: it removes the new `.replay.yaml` files too.

## How a replay works

1. **Check the starting screen** to make sure the app is on the same route.
2. **Replay each recorded action** using the target saved in the recording. e2e waits for controls to appear and stops if a match is ambiguous.
3. **Run the replay checks.** If the result already shows before the next action, e2e stops before dispatching it. An alert seen during recording can appear again before the same action. A new or changed alert stops replay. An alert the last action answered may take a moment to fade: replay waits for it, and fails if it stays. After the final action, every check must pass.
4. **Finish with zero model calls**, or hand off to the agent with a summary of what already ran.

Typed text replays verbatim; secret fills resolve the current secret by name and re-run authorization. Replay finishes as soon as its checks pass, which can happen before content further down the page finishes loading. If the next step checks async content, use `Agent.WaitForAsync` instead of `Agent.AssertAsync`.

Replay waits up to 15 seconds for each action's page and control to appear. After the last action, the destination and result checks share the project's `expect.timeout` (5 seconds by default; its older spelling `assertionTimeout`), capped by the remaining step time. Outside `cache.strict`, replay reserves half the remaining step time (up to 20 seconds) for the agent to inspect a mismatch. Timeout changes apply to existing recordings.

## Inspect and clear the cache

`e2e cache` ports upstream's `cli/cache.ts`. Each subcommand loads the nearest `e2e.config.json` (or `--config <path>`), reads the directory a run would, and exits 0 on an empty store. It exits 2 on a config or file system error, and `clear` also when it could not delete a file.

```bash
e2e cache ls      # one row per recording: test, target, age, steps, file
e2e cache stats   # directory, entry count, size
e2e cache clear   # delete every recording
```

| Command | Prints |
| --- | --- |
| `e2e cache ls` | One row per recording (`TEST`, `TARGET`, `AGE`, `STEPS`, `FILE`): the test and target it was recorded for, its age, how many steps a replay would run (`(truncated)` when the recording hit the action cap), and its file, marked `(edited)` when changed by hand. Rows are grouped by test, then target, oldest first. |
| `e2e cache stats` | The store directory, the number and size of readable recordings, and counts of edited, unreadable, and legacy files and recovery backups. |
| `e2e cache clear` | Deletes recordings (including hand edits), interrupted replacements, and JSON entries from earlier releases, and reports how many files went and how many were edited. Writer locks, `.bak` backups, and files the runner never wrote stay. The directory is removed when nothing is left. A file it cannot delete is named on stderr, the rest still go, and it exits 2. |

| Option | Description |
| --- | --- |
| `--config <path>` | Explicit config path. Default: the nearest `e2e.config.json`. |
| `--cache-dir <dir>` | The store directory, relative to the project root. Default: `E2E_CACHE_DIR`, else `cache.dir`, else `.e2e/cache/`. |

- A recording with no test or target prints `-` in that column.
- A recording the store cannot read is listed on stderr with the reason, such as `invalid YAML at line 3, column 1`, and a run treats it as a miss. The text of the file is not printed.
- A hand-edited recording the store cannot read lists the field that broke it and, for a check, the rule it broke, such as `invalid verify[0].expected: must be a quoted string` or `invalid summary`. The step's cache detail and the `REPLAY_STALE` error say the same. The value is not printed.
- A `cache.store` of your own is code, never in `e2e.config.json`, so the command reads files only and has nothing to refuse (upstream exits 2 for a custom store).

## Trace page

With `trace` on for an attempt, the session writes `.e2e/results/<result>/trace.md` when it is released. The default, `retain-on-failure`, keeps the page of every attempt that did not pass. The page is markdown, for you or a coding agent to open. It names the error and the line to look at, then lists every step with its duration, model calls, the hook it ran in, the cache's decision for an agent step, and how the screen changed since the step before. Under a step it tells the node an action landed on, what an assertion read while it waited, where the page went on its own, and what the app logged meanwhile (console output, uncaught errors, failed requests); the web engine collects the app log. It ends with the screen at failure (the location, a screenshot, the screen as the agent reads it, and for a locator that matched nothing, the nodes closest to what it asked for), the video, and what the attempt ran on. A retry is another attempt in the same report. The run writes one `trace.md` for the test from that report, which still names the earlier attempts; the page's steps are the verdict attempt (a flaky test's last failure). Text from the app is escaped, and secrets are redacted. For the step that ended the attempt, the page shows the last 12 agent turns (tool calls, results, and the loop's notes); the built-in agent and `ToolLoop.CreateToolLoopExecutor` executors record them, and an executor of your own uses `AttachTurns`. A failed locator or matcher also carries its facts on the exception, `E2EException.Details`: the locator, what it expected and observed, how many nodes matched, what it asked for, and how long it waited. See [COMPATIBILITY.md](/compatibility/#trace-page).

## Self-healing tests

A self-healing test keeps passing even when the UI changes under a recorded `Agent.ActAsync` step. e2e replays the recording as far as it still matches the screen, then hands off to the agent to finish the goal. In `read-write` mode, the updated flow is saved automatically once its replay checks pass and the test passes. Such a step reports `ActResult.Cache.Mode` `agent-concluded`.

Take a step recorded with two actions, and a button that was renamed since:

```csharp
[Test]
public async Task Applies_a_discount_code()
{
    await Screen.NavigateAsync("/checkout");
    await Agent.ActAsync("apply the discount code SUMMER");
    await Expect.That(Screen.GetByRole("status")).ToHaveTextAsync("10% off");
}
```

1. The replay types `SUMMER` into the `Discount code` field without a model call.
2. The button had no test id, so the replay looks for it by its recorded name, `Apply`. It's now called `Redeem`, so no control matches within 15 seconds (`ReplayTimeout`). The replay stops with `target-not-found`.
3. The agent gets the step with a record of what the replay did. It reads the screen, sees `Redeem`, and taps it.
4. The agent's replay checks pass and so does the `Expect`. At the end of the attempt, the session saves the new recording, with `Redeem` in place of `Apply`.
5. The next run replays the whole step without a model call.

The replay never guesses. Once the replay has performed an action, a recorded control that no longer matches is a hand-off, never a tap on the closest control.

A replay finds a control by its role, name, text, test id, placeholder, input purpose, and the row, list item, or group it sat in. Exactly one control must match.

When a control has a stable test id, the recording keeps that id and saves the control's label as `actionLabel`. Replay checks the control's exact `actionLabel` against its accessible name, falling back to visible text if there is no name. Either source can supply the same label. If the id moves from `Pay` to `Refund`, the replay stops. The recording adds `withinTestId`, the test id of a parent, when the control's own id repeats or the control sits in a row, a dialog, or a named section. When an unlabelled wrapper holds the id and its only child is a button, the wrapper's id finds that button, until a second button appears in the wrapper.

`within` names the container. A row, list item, or article is named by its title and the other buttons it holds (a button label that only counts something, such as `Like 12`, is left out), and by the groups between it and the control. A region or group is named by its heading, or else by its first text. A recycled row, or a dialog that now asks about another document, stops the replay even when the test ids stay the same.

To let a trailing count change from `Checkout (3)` to `Checkout (5)`, replace `actionLabel` in the recording with `"actionLabelPattern": "Checkout ({integer})"`. For a system dialog whose title changes between OS versions, set `alertText` on the target to the exact message the dialog must show.

A container key recorded before this format can differ from the new one. That replay stops, the step calls the model, and the next pass records it again. When the app generates the test id of a control (`node-<uuid>`) and the recording holds its name, the control is found again by its other fields, as long as they still identify it. A control with no name is found by its place among the unnamed controls of its kind inside the same named row, list item, or group, and a control known only by a generated test id is found by the id pattern the same way, or when it was the only one with that pattern. On the web, an empty painted rectangle such as a canvas node reads as role `box` in the observation, which is what gives such a node a role to be found by. The place counts only at the count the recording saw: when a form is still rendering and shows fewer of those controls, the replay looks again (`ReplayTimeout`) instead of picking one. A control with no name that has twins and no named container to tell them apart ends the replay with `target-not-found`; give it a label, or put it in a named row or group. When several controls match and the recording holds no place for them, the replay ends at once with `target-ambiguous`. A tap, hover, or drag at a point recorded inside a control waits until the point lands inside that control on screen, and a drag that waits for one end stops if a control named like the other end appears meanwhile, or leaves while the recorded point has to pick between them. For such a point, `target-not-found` also covers a control that stayed hidden or outside the viewport. Once replay matches a control by test ID, it keeps that ID while waiting or retrying the action. A same-named replacement without that ID can't take its place. Retries also check the control's observed role, name, placeholder, and input purpose, including details absent from the recording. If the control had a test ID and same-named controls were on screen, the retry needs that test ID too. A drag with an ambiguous drop point stops even while a source already on screen is still loading (hidden, without a box, or out of view). A source not on screen yet still waits. If a test ID changed before replay found the control, replay can still match it by role and name when the recording holds a name and that match is unambiguous. A control recorded with `actionLabel` has no name to fall back to, so a renamed test id stops the replay.
When a row has both a test id and identifying text, replay checks both. A button in the same row can carry the title, so a change to a sibling button's label can also cause a miss. For a region or group, replay checks the heading or, for a named container without a heading, its first text label. This catches a control that keeps its id when a different document opens. Without a stable id, e2e can use the control's role and name or visible text.

For later actions in a step, `RecordedAction.OnPath` records where the agent saw the control. Replay waits for that location before acting. A return to the starting page must match this run's starting location. After an explicit navigation, replay uses the recorded path even if it was also the starting page. Other intermediate paths must match exactly. If the page never appears, the agent can continue from the current page. Strict mode stops before the action. If the app generates a new order URL every run, split creation and payment into separate steps and verify the order before paying.

### Limits and gaps

A recording is `truncated` when the step took more than 50 actions (possible only with `MaxSteps` above 50), typed a value or URL over 4,096 characters or one that holds a registered secret, acted on a control with no usable description (no name, text, test id, or placeholder, and no named row or group to tell it from its twins), or acted inside a container whose identifying label exceeds 300 characters or includes a secret the run learned after reading the screen. The entry is still written with an empty `verify` list, as a record of what happened, but a replay never takes it: the step misses with the reason `truncated` and the agent does it, also under `cache.strict`. No later run ends that miss, so the list reporter says so on the step's line, on every run until the step changes: `✓ adds a note > agent.act "Add a note to the first row" 9.41s · 3 model calls · not replayed: truncated`. On a row too narrow for both, the model calls drop before the notice. No other miss or hand-off is named on the line; the summary row and the trace page tell those. Split the step, or pass the secret as a `Secret`.
If the engine cuts off the accessibility tree, e2e skips recording the step. The missing part could hide a duplicate target or an error alert. Check the step's `Cache.Detail` in the report. Narrow the view, for example by filtering a large table, before recording again.

A `gap` is an action the cache can't repeat: a mutating [project tool](/features/project-tools/), a read-only project tool whose call can't replay ([Cached runs](/features/project-tools/#cached-runs)), a tool a [custom executor](/features/custom-executors/) brings itself, or a value the agent read off the screen, typed after it saw a screenshot, or worked out from the date. Recording stops at the first gap: the cache stores nothing after it, and a replay performs everything before it and hands the step to the agent, which does that part with the model. Under `cache.strict`, a gap fails with `REPLAY_MISSING`. The recording keeps the rule that flagged a typed value in the `derived` field of its gap (`DerivedReason`), and a replay that stops there reports it as `Cache.Derived` of the step (`step.cache.derived` in the report): `whole-node` (a control's whole name or text), `minted-token` (a code or id the app showed as its own word, any value typed into a field marked `autocomplete="one-time-code"`, or into the focused field in a step that showed one), `date`, or `pixels`. The same rules mark a read-only tool call whose input holds such a value as a gap. Values from the instruction or `params`, and values the agent composed itself, replay, except in a one-time-code field or the focused field in a step that showed one: there only a whole value of two or more characters that the instruction or `params` spell out replays. Put stable values in `params`. The same rule applies to individual characters entered with `press` or `pressKey`. A recording that stops at a gap is still written, with empty checks, and omits the summary from the agent.

A read-only project tool's call is a recorded action of its own: the replay runs the tool again, and the step goes on only when it returns what it did before, so a value the agent typed from its output replays while the output stays the same. A recording made before this change skips read-only tools, and replays any text typed from them without calling the tool: delete the entry to record the step again.

Values typed in a row into several fields, with only taps or `Tab` between them, are also judged joined. A code the page showed, typed one digit per box or three and three, makes the recording a gap from its first piece, even when no field declares a purpose, as no field does on iOS and Android.

The agent's first prompt lists the actions the replay already performed, says why it stopped (`Replay stopped (target-not-found) after 1 of 2 recorded actions.`), and tells it to continue from the current screen without redoing them. When the result already showed before an action, an unexpected alert appeared, or the recorded checks do not hold after the last action (`end-mismatch`), the replay stops. When the result already showed before replay began, the step is a miss and the agent runs it from the beginning. After a replayed action, the executor runs in verify-only mode: it only observes and screenshots and judges whether the step took effect, and cannot act again (`StepExecutorContext.VerifyOnly`). An alert seen during recording can appear again before the same action; a new or changed alert stops replay. When an action failed and may have reached the app (`action-uncertain`), the prompt adds a warning to verify the current state before doing anything like it again, and the notice says the replay stopped before any recorded action completed when the first one is that action. When a replay ran read-only project tools, the prompt lists each call with the trimmed JSON the tool returned (as data, not instructions), and leaves out an output that holds a secret. The replayed actions count toward the step's action budget and deadline. When the replay stops before it performs any action, whatever the reason (the target is not found or is ambiguous, the recording has a gap, the entry is invalid, the recording started on another screen (`wrong-context`), or the first action failed (`action-failed`)), the step is a miss, not a hand-off. A first action that may have reached the app (`action-uncertain`) is a hand-off with no completed action, so the agent is warned before it acts again. A miss: outside `cache.strict`, the agent runs it from the beginning with no notice, and under `cache.strict` the step fails with `REPLAY_STALE` (except for `gap`). A custom executor gets the hand-off in `StepExecutorContext.ReplayedPrefix` and the verify-only flag in `StepExecutorContext.VerifyOnly`, and must judge or continue from the current screen as that says.

A healed step saves a fresh recording in `read-write` mode when its replay checks pass and the test passes, unless the store rejected the write (`not-written`). Otherwise the stale entry is removed, for instance if the step failed or had no valid checks (a later passing check does not confirm a step that was still unchecked when an [`Expect.Soft`](/features/assertions/) assertion failed; steps that run after it are still saved when a later check passes).

When no model answered, the entry stays as it is, unless a failure on the app implicated an unconfirmed act: settlement then evicts it. A cancelled run writes nothing, so the entry stays too. The trace page's `cache:` line says what happened, and `ActResult.Cache` carries the same record (`ReplayedActions`, `TotalActions`, `Reason`, `Detail`).

The agent heals toward the goal in the instruction, not toward the recorded clicks. If the discount button moved, the agent finds it. If discounts stop working, the step or the check after it fails. A goal can still pass in a way you didn't intend, for example with a different discount, so follow each `ActAsync` with a deterministic check of the result, such as the `ToHaveTextAsync("10% off")` above. That check runs on every run, replayed or healed.

In CI (`CI` set and `cache.mode` unset), the cache is `read-only`, so a healed step isn't saved back to disk and will hand off (and pay for model calls) on every CI run until you update it. Rerun locally in `read-write` mode and commit the changed `.e2e/cache/*.replay.yaml` files. If you'd rather fail CI immediately instead of calling a model, run CI with `cache.strict`. A step whose recording no longer replays fails with `REPLAY_STALE`, and a step with no recording fails with `REPLAY_MISSING`; neither makes a model call. The message ends with how to re-record it (`REPLAY_MISSING` says to record it, and to commit the new entry): a `read-write` run with `cache.strict` set to false, then commit the changed entry under the cache directory (`.e2e/cache`, `cache.dir`, or `E2E_CACHE_DIR`, relative to the project). A cache directory outside the project is named by its absolute path with no commit to ask for, and a custom `cache.store` is named as the place the run writes the new entry. A recording names the test and target cut to 300 characters; `metadata.call` digests the whole redacted names with the rest of the call, so two steps whose names agree in their first 299 characters stay apart under the strict check. A step whose test id (the `testId` in `report.json`), target name, or agent name is over 300 characters reads as missing (`REPLAY_MISSING`) under `cache.strict` when an earlier version recorded it under another key, until a `read-write` run records it again.

You can omit the model key in CI if every `ActAsync` replays from the committed cache, every `AssertAsync` reuses its recording, and all checks use locators. A missing or stale recording that falls back to calling the model, `WaitForAsync`, and an `AssertAsync` without a matching recording need an explicit model. Without one, the call fails with `MODEL_UNAVAILABLE`. With `E2E_NO_CACHE=1` (or `"cache": { "mode": "off" }`), the built-in agent checks for a model before the first step.

A step recorded by an earlier release also fails under `cache.strict` with `REPLAY_MISSING` and the reason `no-entry` when the path to one of its `Values.Unique(...)` values contains `|` or `}}`, or ends in `}`: strict mode can't tell that its cache key changed. In a placeholder, `|` is spelled `~2` and a `}` that could begin the closing `}}` is spelled `~3`, so such paths round-trip and a replay fills the current value. Refresh the recording with a `read-write` run with `cache.strict` set to false, then commit the changed entry.

## Rerun a test while you fix it

While you fix a failing test, run only that test (`dotnet test --filter "FullyQualifiedName~<Class>.<Method>"`; use `=` with the full name when another test name contains it) and keep the cache `read-write`, the local default, and outside `cache.strict`, which never writes. With `CI` set, an unset mode is `read-only`. A failed run keeps the recordings a later passing check confirmed before the failure, and the next run replays those goals without model calls, as long as each replay still matches the screen. For a MAUI app you drive through DevFlow, [the .NET MAUI guide](/get-started/maui/#drive-the-app-through-devflow-preview) has the loop: `dotnet watch` applies your edit to the running app, and you run the one test again.

1. Set `actionTimeout` to `5000` while you iterate, so a wrong locator fails after 5 s instead of 30 s.
2. Don't rename the test or its class, or reword a goal that passes. Each causes a miss: a rename for every goal in the test, a reworded goal for itself.
3. Take NUnit `[Retry]` off the test (xUnit v3 has none). Only the first attempt replays outside `cache.strict`, so a retry calls the model for every goal.
4. When the test passes, run it one time with `"cache": { "mode": "off" }`. Every goal calls the model, which shows the agent still reaches it without a recording.

Each secret reads `E2E_SECRET_<NAME>` first, then the config value. `null` means the variable is required. A test gets one with `Secrets.Get("stripe-key")`. A `credentials` entry (`{ "admin": { "username": "...", "password": "..." } }`) is an account whose password is the secret `admin.password`. `E2E_USER_ADMIN_USERNAME` and `E2E_USER_ADMIN_PASSWORD` win over the config, and a `secrets` entry cannot take the name `admin.password`. A provider, set in code with `E2EConfig.WithSecretProvider` or `WithCredential`, takes the place of a value and is asked on every fill. `Secrets.Get` reads `secrets` entries only; a name it does not know fails with `secret "name" is not configured; add it to config.secrets (launch({ secrets }) in a program) or set E2E_SECRET_NAME`, and for a credential or its `<name>.password` it adds `; credential "admin"'s password is credentials.user("admin").password`. The account is `Credentials.User("admin")`, and its `Password` is redacted like any secret. Secret values passed to an act never enter cache entries: a name or test id that shows one is stored as `<secret:name>`.

A fixture overrides any value with the matching property, such as `BaseUrl`, `CacheMode`, or `ActionTimeout`, or replaces the whole config by overriding `Config`.

## Replay details

- Filter by class and method, not the project or the suite:
  `--filter "FullyQualifiedName~<Class>.<Method>"`. A filter that matches no
  test runs nothing, so check the name after you rename a class or method.
- Set `"actionTimeout": 5000` in the config (or `ActionTimeout` on the
  fixture) while you iterate: a locator that matches nothing fails in 5 s
  instead of the default 30 s. It also bounds each action inside an agent
  step, so keep it longer than the slowest screen takes to load. A call's own
  timeout still wins. An `Expect` already gives up after 5 s by default
  (`assertionTimeout`).
- A call's `Timeout` of `TimeSpan.Zero` sets no deadline of its own: the call
  waits until the test timeout instead of failing at once. It works on locator
  actions, `WaitForAsync`, `Expect` matchers, `ToHaveScreenshotAsync`,
  `WebContext.GotoAsync`, `WaitForResponseAsync`, `WaitForRequestAsync`, `WaitForScreenAsync`, and `WaitForDownloadAsync`. A
  negative `TimeSpan` fails with `INVALID_ARGUMENT` (`INVALID_CONFIG` from `Expect.Poll` and `ToPassAsync`, which also refuse a bad `Intervals` list, and a deprecated `Interval` that is zero or negative or set beside `Intervals`). `Expect.Poll` and
  `Expect.That(block).ToPassAsync()` with a zero
  `Timeout` retry until the cancellation token you pass ends. `Agent` calls take a positive
  `Timeout` only: zero or less is `INVALID_ARGUMENT`.
- Keep the replay cache on. A failed run keeps the recording of every completed goal
  a later check or wait confirmed (the wait closing the arrange block, topic
  `writing-tests`), and the next run replays those with no model call. New,
  changed, and failed goals call the model, and so does a replay the trace page
  shows as handed off. A handed-off goal's first prompt lists the replayed
  actions, says `Replay stopped (<reason>) after N of M recorded actions.`, and
  tells the agent to continue from the current screen without redoing them;
  an `end-mismatch` after replayed actions runs the executor in verify-only mode, judging the current screen without acting again, and an
  action that failed with an unknown commit state adds a warning to verify the
  current state first. A replay that stops before it performs any action, for
  whatever reason (`action-failed` included), is a
  miss, not a hand-off, except when the first action failed with an unknown commit state (`action-uncertain`), which hands off with no completed action so the agent is warned before it acts again: outside `cache.strict` the goal calls the model from the top
  with no notice, and under `cache.strict` it fails with `REPLAY_STALE`
  (`REPLAY_MISSING` for a `gap` or `truncated` recording). A replay that
  `cache.strict` stopped partway reads `missed` with `ReplayedActions` set, since no
  agent took over. A `truncated` recording never replays, and no later run
  ends that miss, so the list reporter ends the step's line with
  `not replayed: truncated` on every run until the step changes; the `End`
  progress (`StepProgress.Cache`, a `StepProgressCache` with `Mode` and
  `Reason`) carries the cache's part for `OnStep` and custom reporters, and the message says how to re-record: a `read-write` run with
  `cache.strict` set to false, then commit the changed entry under the cache directory. A `gap` is an action the cache can't repeat: a mutating
  project tool, a read-only project tool whose call can't replay (see [cached runs](/features/project-tools/#cached-runs)),
  a tool a custom executor brings itself, or a value the agent read off the screen, typed after it saw a
  screenshot, or worked out from the date (the recording's `derived` field,
  and `Cache.Derived` of a step whose replay stopped there, name the rule: `whole-node`, `minted-token` (also any value typed into an `autocomplete="one-time-code"` field, or into the focused field in a step that showed one, where only a whole value of two or more characters that the instruction or `params` spell out replays), `date`, or `pixels`). Recording stops at the first gap. Values
  from the instruction or `Params`, and values the agent composed itself,
  replay, so put stable values in `Params`. Values typed in a row into several fields, with only taps or `Tab` between them, are also judged joined: a code the page showed, typed one digit per box or three and three, makes the recording a gap from its first piece, even when no field declares a purpose. `AssertAsync`, `WaitForAsync`,
  and `ExtractAsync` always call the model, and `AssertAsync` calls it when it
  can't reuse a recording. Leave `cache.mode` at `read-write` rather than
  `off`: `off` sends every goal to the model again. To run once against the agent
  (a new model, or the one run with no cache after a test passes), set
  `E2E_NO_CACHE=1` for that run: it turns the cache `off` over the config, in CI
  too, and records nothing. Each step still runs and calls the model instead of
  replaying cached actions. `E2E_CACHE_DIR_OVERRIDE=<dir>` is upstream's `--cache-dir` for
  that run (over `E2E_CACHE_DIR` and `cache.dir`). Only a `read-write` cache
  records: the local default, but not with `CI` set and no cache mode in the
  config, nor under `cache.strict`. A cache of your own is an `IStepCache` set with
  `E2EConfig.WithCacheStore`: it has `Writable` (false when it never writes or deletes),
  `Read`, `Delete`, and `Write`, which returns the bytes it wrote, or `null` when it
  did not write (the step then reports `NotWritten`, not `Saved`). A stopped run (Ctrl-C, a command your
  tool's timeout kills) saves nothing, so give the command a timeout longer
  than the test. A replay passes when its recorded replay checks hold on the
  recorded route; after the last action they share the project's
  `expect.timeout` (5 seconds by default; its older spelling
  `assertionTimeout`), and outside `cache.strict` the replay reserves half the
  remaining step time (up to 20 seconds) for the agent to inspect a
  mismatch. Use `pattern` for a label with a changing number, such as
  `Download {positive} Mbps` or `Order #{integer}`, and `exact` for a specific
  amount. An alert seen during recording can appear again before the same
  action; a new or changed alert stops replay. An alert the last action
  answered may take a moment to fade: replay waits for it. A run summary would count the
  cache by step in a `Cache  4 replayed · 1 handed off · 1 missed · 1 not saved`
  row (not saved: steps of passing and flaky tests whose recording was not
  written, usually because the agent returned no valid replay checks or the
  engine could not confirm an action took effect); the port's internal
  `ListReporter` renders it, but only `e2e explore` prints a run summary (#799),
  so a test run does not show it. Read `ActResult.Cache` for a step instead.
  The same renderer quotes the app's first 3 errors in a failed test's block,
  under its `app N errors logged` row; that is not shown today either. On a
  terminal it also paints a live window (the running files and tests with a
  ticking clock, each agent step's model turns and tool calls, and the
  summary), and it prints a test's console output (`OutputEvent`, which a
  reporter of your own receives) above it; nothing shows these today.
  A `navigate` to a full URL on the app records as its path, query, and
  fragment and replays on the origin the app runs on then, so a recording
  follows the app to another port or host; re-record older entries to pick
  this up.
- Don't rename the test or its class, and don't reword a goal, change its
  params, or change the agent's `context` once a goal passes. Each is part of
  a recording's key, so every goal it touches records again by calling the model. Fixing a
  locator or an expectation keeps the recordings. Changing an earlier `ActAsync` invalidates every later recording in the same attempt, for both `ActAsync` and `AssertAsync`, even when its wording stays the same.
- `AssertAsync` and `WaitForAsync` take `Params` like `ActAsync`, so
  `AssertAsync("the table shows company {name}", new AssertOptions { Params = ... })`
  checks the value the act typed. The judge sees a `Secret` by name only: check
  a secret's value on screen with a locator assertion.
- Use `Values.Unique(...)` for a fresh value you enter into a field (a
  timestamped name, a fresh email), and plain params for choices and targets,
  so a new plan or row gets a new recording. The recording stores a reference
  to the param for the field it fills, and the replay fills that field with
  this run's value. See [fresh input limits](/reference/agent/#fresh-inputs).
  Such a step keeps no agent summary, so its replay reports `step passed` and
  never quotes the recording run's value.
  A recording that cannot use this call's inputs safely is a miss
  (`invalid-entry`, with the reason in the step detail), and a `Values.Unique`
  value cannot contain `{{param:`.
- A recording made by an earlier release of a step on a `<select>` may hold its option
  list as the control's text, which the screen no longer reads. Such a step
  records again once; under `cache.strict`, re-record it first.
- Take `[Retry]` off the test while you iterate (NUnit only; xUnit v3 has no
  retry). The first attempt replays; outside `cache.strict`, each retry calls
  the model for every goal and waits out the failure again.
- Once the test passes, put `actionTimeout` back and run it one time with
  `"cache": { "mode": "off" }`: every goal calls the model at the config's
  timeouts, which shows the agent still reaches it without its recordings.
  Then set the mode back.

## Cache keys and strict mode

- With `cache.strict`, `ActAsync` never calls a model: it replays its recording when its replay checks hold, or fails, and a retry replays too.

  | The step's recording | Result |
  | --- | --- |
  | Replays whole, its replay checks holding on the recorded route | Passes, no model call. |
  | Stopped matching the app (a replay check failed), its cache key changed, or its entry is invalid or unreadable | Fails with `REPLAY_STALE`. |
  | Doesn't exist (a new or edited instruction or params), or the store can't be read | Fails with `REPLAY_MISSING`. |
  | Has a `gap` or is `truncated`, or never saved because it had no valid checks or complete screen | Fails with `REPLAY_MISSING`. |
  | Stops at a read-only [project tool](/features/project-tools/#cached-runs) that threw, returned other output, or returned output that can't be cached | Fails with `REPLAY_MISSING`. |

  A `REPLAY_MISSING` with reason `no-entry` adds: If a read-write run saved nothing, check its cache detail for an incomplete accessibility tree or missing checks.

  Both failures are configuration errors, and a strict run never writes or
  deletes an entry. Actions that ran before the failure still affect the app;
  for example, a missing second recording can leave an order created by the
  first step. To record a missing step or re-record a stale one, run
  `read-write` with `cache.strict` off, commit the new or changed entry, and
  delete the old file once nothing replays it. A step with a `gap` or
  `truncated` recording can't run under strict mode however often you record
  it: pass the value it types through `Params`, split it into smaller goals,
  or drive that part with `Screen` calls. The same goes for a step that is never
  saved: one without valid replay checks (or whose checks do not prove its last
  action), one where the agent takes no action because the screen already shows
  the result, or one whose screen gave no complete accessibility tree. If a step
  only checks the screen, use `Agent.AssertAsync` or a locator assertion instead.

  A test marked as expected to fail keeps no recording of an `ActAsync` step
  after its last passing check, when it fails as expected: a read-write run
  saves none and evicts the one it had, so under `cache.strict` that step fails
  the test with `REPLAY_MISSING`. Put a passing check between the step and the
  expected failure. If the step itself is the expected failure, leave the test
  out of the strict run.

  When a step stops at a read-only tool, the
  error names the tool and the reason (changed output, threw, or uncacheable output)
  without printing the output or the error message: make the tool return the same
  data on every run, re-record the step if the change is permanent, or leave the
  test out of the strict run. Only the built-in file store can tell
  a changed cache key apart: with a custom `IStepCache`, that step fails as
  missing, and so does a step whose cache directory can't be listed (the
  message says the store could not be read). An executor with
  `Cache = ExecutorCache.Off` fails its `ActAsync` steps with `REPLAY_MISSING`.
  `cache.strict` with the cache off is `INVALID_CONFIG`.
  Strict mode applies to `Agent.ActAsync`. An assertion that matches a
  recording reuses it without a model call; an assertion without a matching
  recording still calls the judge, and `WaitForAsync` and `ExtractAsync` always
  call their model.
- Secret values never enter cache entries: a secret an act received in
  `Params` that shows in a control's name, text, value, placeholder, or test id
  is stored as `<secret:name>`.
- An entry's file name ends in the first 16 characters of its key, the SHA-256 of a key that holds the cache format (schema 2), the
  replay policy version, the test, the target, the engine's name, the app's
  identity, the normalized instruction, its params, which
  repeat of the call it is, the agent (its name and a hash of its redacted
  `context`), and `previousKey`, the hash of the previous `ActAsync` call's key
  in the attempt. An assertion's key holds the same `previousKey` but does not
  replace it. Changing an earlier `ActAsync` invalidates later recordings that
  follow it, for both `ActAsync` and `AssertAsync`, even when their wording stays the same; steps before the edit
  keep theirs. If a test sometimes skips an act, record both paths before
  running in strict mode. The engine's package version is not in the key. The
  app identity (the target's `appIdentity`, else the engine's) and `environment`
  are in the key; this port has no `projectId`, so that part is a constant.
  The file keeps the whole key and one digest of the call as `metadata.key` and
  `metadata.call`, and fingerprints of the parts outside the step as
  `metadata.context`, which `cache.strict` reads to say what changed.
- Recordings no longer key on an engine contract version (engine contract 2),
  so every recording made before that release misses the cache once: a run
  records it again, and under `cache.strict` the step fails with `REPLAY_STALE`
  until a `read-write` run re-records it. Commit the new entries and delete the
  old ones.
- Upgrading from a version before this format (`trace-2`, schema 2) invalidates
  every recording. Re-record in a `read-write` run without `cache.strict`,
  commit the new entries, and delete the old files. Under `cache.strict`, a
  step whose only recording is an old one fails as `REPLAY_MISSING`, not
  `REPLAY_STALE`.

---
title: Caching and self-healing
description: "Learn how the e2e replay cache records a passing agent step and its replay checks, replays it without a model call, heals when the screen changes, and shows up on the trace page."
sidebar:
  label: "Caching & self-healing"
---
After an `Agent.ActAsync` step passes, the replay cache saves its actions and a few checks that prove the step worked. Future runs replay those actions with zero model calls. If the UI changed and a control or check no longer matches, the agent takes over from the current screen. See [Self-healing tests](#self-healing-tests).

A run summary counts how often e2e reused a recording:

```text
        Cache  4 replayed · 1 handed off · 1 missed · 1 not saved
```

`not saved` counts steps that passed without a recording, usually because the agent couldn't name a check that proves the step worked. Only `e2e explore` prints a run summary today, so in a test run read `ActResult.Cache` for a step instead.

## How a replay works

1. **Check the starting screen** to make sure the app is on the same route.
2. **Replay each recorded action**, waiting for controls to appear and stopping if a match is ambiguous.
3. **Run the replay checks.** If the result already shows before an action, e2e stops before dispatching it. After the final action, every check must pass.
4. **Finish with zero model calls**, or hand off to the agent with a summary of what already ran.

Typed text replays verbatim; secret fills resolve the current secret by name and re-run authorization. Replay finishes as soon as its checks pass, which can happen before content further down the page finishes loading. If the next step checks async content, use `Agent.WaitForAsync` instead of `Agent.AssertAsync`.

## When a recording is written

When `ActAsync` finishes, the agent names up to six [replay checks](/reference/config/#replay-checks) that prove the step worked, such as a confirmation banner or a checked box. Every check must pass right away, and at least one must be new since the step reached that screen.

In `read-write` mode, e2e saves the recording as a `.replay.yaml` file under `.e2e/cache/` when the test passes:

```csharp
[Test]
public async Task Adds_an_item()
{
    await Screen.NavigateAsync("/products/sku-1");
    await Agent.ActAsync("Add this product to the cart");
    await Expect.That(Screen.GetByRole("status")).ToHaveTextAsync("1 item");
}
```

- **Partial failures keep confirmed setup.** If a test fails later, e2e still saves earlier steps confirmed by a passing check (a locator assertion, `Locator.WaitForAsync()`, `Agent.AssertAsync`, or `Agent.WaitForAsync`) and evicts the broken replay. Put a quick `Locator.WaitForAsync()` after setup steps to keep them cached while debugging.
- **Model outages don't wipe your cache.** If a run fails only because the model couldn't be reached (missing key, rate limit, or outage) or you cancel the run, existing recordings stay untouched.
- **Verify side effects when the UI isn't enough.** Replay checks verify what the app showed on screen. For critical flows like payments, check the order reference or use [`OnAction`](/reference/config/#verify-payments-during-replay).

## Assertion checks

`Agent.AssertAsync()` always reads the current screen. On a passing assertion, the built-in judge can save up to six element checks. Future runs skip the judge only when both the checks pass and the full screen matches what was recorded. Even an unrelated text change triggers a model call.

`Agent.WaitForAsync`, `Agent.ExtractAsync`, visual or exploratory assertions, assertions with `Values.Unique` parameters, and custom executors always call the model. See [assertion checks](/reference/config/#assertion-check-details).

## What must match

A cache entry belongs to one test, instruction, set of params, and agent. A cache miss happens if you:

- rename the test or its class,
- change the instruction or an ordinary param,
- switch to another configured agent, or change the agent's `context` or a test's `[AgentContext]`,
- switch engines, or change the target, `appIdentity`, or `environment`,
- change an earlier `ActAsync` in the same test (later recordings in that attempt record again too).

Changing the model doesn't cause a miss. To evaluate a new model, set `E2E_NO_CACHE=1` for the run.

Dynamic values like timestamps or generated emails miss on every run. Wrap them in `Values.Unique(...)` so e2e substitutes the new value during replay:

```csharp
await Agent.ActAsync(
    "Enter {name} and tap Create company",
    new ActOptions { Params = new Dictionary<string, object?> { ["name"] = Values.Unique(name) } }
);
await Expect.That(Screen.GetByRole("heading", name)).ToBeVisibleAsync();
```

Use `Values.Unique` for text entered into fields, and plain params for choices and targets so a new plan or row gets its own recording. See [fresh inputs](/reference/agent/#fresh-inputs).

For preview URLs that change on every deploy, set a stable [`appIdentity`](/reference/config/#app-identity-and-environment) on the target. To share recordings with `localhost`, use the same `appIdentity` locally, set `environment` to `"test"` on the preview, and give the preview `CacheMode.ReadOnly` so it can't overwrite or delete local recordings.

## Modes

`cache.mode` is `off`, `read-only`, or `read-write`. Unset, it is `read-write` locally and `read-only` when `CI` is set.

```json
{ "cache": { "mode": "read-write", "dir": ".e2e/cache" } }
```

`E2E_NO_CACHE=1` turns caching off for one run. To share one cache directory across checkouts or worktrees, set `E2E_CACHE_DIR` ([details](/reference/config/#share-the-cache-across-checkouts)). A store of your own, the file store's limits, and the other overrides are in [cache mode and stores](/reference/config/#cache-mode-and-stores).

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

The replay never guesses. Once the replay has performed an action, a recorded control that no longer matches is a hand-off, never a tap on the closest control. See [how controls are matched](/reference/config/#how-controls-are-matched) and [what the agent is told](/reference/config/#what-the-agent-is-told).

The agent heals toward the goal in the instruction, not toward the recorded clicks. If the discount button moved, the agent finds it. If discounts stop working, the step or the check after it fails. A goal can still pass in a way you didn't intend, for example with a different discount, so follow each `ActAsync` with a deterministic check of the result, such as the `ToHaveTextAsync("10% off")` above. That check runs on every run, replayed or healed.

In CI the cache is `read-only`, so a healed step isn't saved and hands off on every CI run until you record it again locally and commit it. To fail CI instead, see [Fail on a stale recording](#fail-on-a-stale-recording).

## Commit the replay cache

`e2e init` adds `.e2e/cache/` to `.gitignore`. To share recordings with your team and CI, replace that line with these rules, which keep recovery copies, locks, and temporary files out of Git:

```gitignore
.e2e/cache/*
!.e2e/cache/*.replay.yaml
```

CI defaults to `read-only`, so recordings only change on local runs. Recordings you [edit by hand](/reference/config/#review-and-edit-recordings) are never overwritten or evicted.

> **Warning:** Recordings include any text you type or put in the instruction unless e2e recognizes it as a secret. A generated credential can also appear in a check or summary. Review cache diffs before committing or sharing them.

Upgrading from a release that wrote `.json` recordings? They no longer replay. See [Replace JSON recordings](/reference/config/#replace-json-recordings).

## Fail on a stale recording

By default, if a committed recording stops matching the app, the agent takes over and CI pays for model calls until someone updates the cache. With `"cache": { "strict": true }`, `Agent.ActAsync` never calls a model. It replays or fails:

| The step's recording | Result |
| --- | --- |
| Replays whole | Passes, no model call. |
| Stopped matching the app, cache key changed, malformed or unreadable recording, or renamed tool | Fails with `REPLAY_STALE`. |
| Missing, store can't be read, `truncated`, has a `gap`, or a read-only tool threw, returned other output, or returned uncacheable output | Fails with `REPLAY_MISSING`. |

Neither failure calls a model, and strict mode never writes or deletes cache files. Actions that ran before the failure still affect the app. To refresh a stale or missing step, run the test locally in `read-write` mode with `cache.strict` off and commit the updated `.replay.yaml` file.

Strict mode applies to `Agent.ActAsync`. An `Agent.AssertAsync` without a matching recording still calls the judge. For CI with no model key, use recorded `ActAsync` steps and locator assertions. See [strict mode](/reference/config/#strict-mode).

## Rerun a test while you fix it

Keep the cache in `read-write` mode (the local default) while you iterate on a failing test, so confirmed setup steps replay with no model calls:

1. Run only the test you're fixing: `dotnet test --filter "FullyQualifiedName~<Class>.<Method>"`.
2. Don't rename the test or reword a passing goal, since that causes a miss.
3. Take NUnit `[Retry]` off the test: retries skip replay and call the model.
4. Once it passes, run once with `E2E_NO_CACHE=1` to confirm the agent still reaches the goal without a recording.

More on filters, timeouts, and what replays is in [replay details](/reference/config/#replay-details).

## Inspect and debug the cache

```bash
e2e cache ls                # one row per recording: test, target, age, steps, file
e2e cache stats             # directory, entry count, size
e2e cache clear             # delete every recording
E2E_NO_CACHE=1 dotnet test  # rule out the cache for one run
```

For stop reasons, recording limits and gaps, `.replay.yaml` fields, and manual editing, see the [replay cache reference](/reference/config/#replay-cache).

The `cached` percentage in AI usage is the provider's prompt cache. It lowers the cost of a model call. The replay cache skips the call.

## Next

- [Replay cache reference](/reference/config/#replay-cache): stop reasons, limits, YAML fields, and editing recordings.
- [CLI reference](/reference/cli/): `e2e cache ls`, `stats`, `clear`.
- [Debugging a run](/features/debugging/#traces): the trace page shows the cache's decision for each step.

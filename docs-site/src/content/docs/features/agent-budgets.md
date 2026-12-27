---
title: Observation limits and token accounting
description: "How the agent cuts a dense screen to fit maxObservationBytes, maxInputTokens, and maxContextBytes, what a refused request does, and how a custom model reports token usage."
sidebar:
  label: "Observation limits"
---

The agent sends the model a redacted text snapshot of the screen plus your `context`. Three limits keep that request inside the model's window. Set them under `agents.<name>` in `e2e.config.json`; `AgentOptions`, `E2ESessionOptions`, and the fixture take the same values as `MaxObservationBytes`, `MaxInputTokens`, and `MaxContextBytes`.

| Limit | Default | What it caps |
| --- | ---: | --- |
| `maxObservationBytes` | 262144 | The size of one observation |
| `maxInputTokens` | 64000 | The whole request, `context` included. Checked before sending for a judgment only |
| `maxContextBytes` | 16384 | The `context` text |

## Truncation

A dense screen is cut to fit `maxObservationBytes` and `maxInputTokens`. The cut observation ends with the marker line `[observation truncated at the resolved observation byte limit]`, and the step's `observationTruncated` is set, which the failure report's `steps` entry also shows.

`maxContextBytes` is a byte limit, but the `context` it allows counts against `maxInputTokens`, so raise both together. Loading the config rejects an agent whose `context`, the instruction reserve, and the minimum observation together exceed `maxInputTokens`.

A judgment (`AssertAsync`, `WaitForAsync`, `ExtractAsync`) still over `maxInputTokens` fails with `STEP_BUDGET_EXHAUSTED` before the request is sent. `ActAsync` is not checked this way: a long act request reaches the provider and can fail with `CONTEXT_OVERFLOW` (see below).

## When the provider refuses a request as too large

A judgment ends with `CONTEXT_OVERFLOW`. `ActAsync` shrinks its history once first: it drops every superseded screen and cuts text past 16,384 characters, then sends the request again. A second refusal is `CONTEXT_OVERFLOW`. Set `ToolLoopExecutorOptions.InconclusiveOnOverflow = true` to fail with `ASSERTION_INCONCLUSIVE` instead.

## Token accounting

A model reports tokens, cache tokens, and cost in `ModelResponse.Usage` (a `ModelCallUsage`). A call with no `Usage`, or with one side of the token counts missing, marks the step's `tokenAccounting` as `adapter-upper-bound`: the totals are an estimate, not what the provider billed. An executor that answers a `WaitForAsync` or `ExtractAsync` question (`AnswerAsync`) without both token counts gets upper-bound counts, marked the same way.

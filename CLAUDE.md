# e2e-dotnet

This repo is a .NET port of [e2e-inc/e2e](https://github.com/e2e-inc/e2e). See CONTRIBUTING.md and COMPATIBILITY.md.

## Porting an upstream change

- Port every test that the upstream commit adds or changes. Keep its name, steps, and assertions.
- A test that needs a real model or a testbed page is still a test to port. Port the page too. Run the test as a real-model test (`[Category("RealModel")]`, like `samples/TodoMvc`).
- When the port adds or changes public API or user-visible behavior, update `skills/e2e-dotnet/SKILL.md` and the guides in `docs-site/src/content/docs/` in the same PR. Regenerate the API reference with `npm run api` from `docs-site/` when public XML documentation changes. Mirror what upstream's `skills/e2e/references/*.md` and `docs/**/*.mdx` say about that member, in the port's C# names.
- Skip an upstream test only when the port has no such feature at all (for example, tracing). Name each skipped test and the reason in the PR report.
- Lay out ported tests like upstream:
  - Each upstream test file is a directory, named in PascalCase. `protected-app-options.test.ts` becomes `ProtectedAppOptions/`.
  - Each `describe` in that file is one test class file inside the directory. `describe('web({ locale, timezoneId })')` becomes `ProtectedAppOptions/WebLocaleTimezoneIdTests.cs`.
  - Each `it` is one test method, named after the `it` text.
  - A class holds every `it` of its upstream `describe`, not only the ones the commit adds.
  - Tests outside any `describe` go in `<Directory>/<Directory>Tests.cs`.
  - The directory sits in the test project that runs the test, and the namespace follows it: `E2E.Tests.ProtectedAppOptions`.
- In the test projects under `tests/`, every test ports an upstream `it`, except as the next rule allows. If an upstream `it` covers the behavior, even in part, port that `it` instead of writing your own test.
- .NET-only code may keep tests that have no upstream `it`, when no upstream `it` covers that behavior. Examples: model providers, the SigV4 signer, launch timeouts, adapters. Name each such test in the PR report.
- The sample tests under `samples/` (the TodoMvc and Ledger samples) have no upstream `it`. They are required. Do not remove them.
- A ported test checks everything its upstream `it` checks. If a part needs a feature the port does not have, name it in the PR report. Do not keep an upstream name on a test that checks only part of it.
- A port follows upstream's structure and names. Every new type, method, field, constant, or file in `src/` must map to an upstream function, class, or constant (in C# casing). It lives in the equivalent file, with the same owner, and keeps upstream's split of responsibilities.
  - Before you add a symbol, find its upstream counterpart. Read e2e-inc/e2e with `gh api`. Reuse its name and place.
  - A name upstream does not have is allowed only for a .NET-only concern (dependency injection, nullable handling, test fixtures, and the .NET-only code listed above, such as model providers and the SigV4 signer). An `Async` suffix is fine. The PR report names each such symbol and the reason.
  - Example: PR #249 first added `PerformTargetedAsync`. Upstream has `commitTargeted` calling a private `targeted` in `agent/action-dispatcher.ts`, and `feed.relocate` on the observation feed. The port uses those.
- Extract each upstream function that upstream's tests call directly (for example `replayTrace` and `ReplayHost`). Put it in the equivalent file, so those tests port as written.
  - Before you port a test, open the upstream `it`. Check what it calls and what it asserts, not only its name.
  - If the port lacks a function the upstream test calls, the port test checks only part of it. Rename it, list it as partial in the PR report, and file an issue to extract the function.
  - Example: PR #380 first had a test named like upstream's action-uncertain `it`. It ran through the whole agent, because the port had no `replayTrace`.

## Web engine: moving to upstream's CDP engine

The owner decided (issue #4948) to replace `Microsoft.Playwright` in the web engine with a port of upstream's CDP engine, `packages/web/src/chromium/**`, which drives Chromium, Firefox and WebKit. The slices, in order: shared CDP transport (#5007), install and launch (#5008), page (#5009), observation and locators (#5010), actions (#5011), network and storage (#5012, needs only #5009), screenshots, video and other services (#5013), surface and providers (#5014), and the cutover that removes Playwright (#5015). The new code lives in `src/E2E/Engine/Cdp/` (upstream `packages/dom/src/cdp`) and `src/E2E/Engine/Chromium/` (`packages/web/src/chromium`), and `WebEngine` does not use it before #5015.

Until #5015 merges, the Playwright engine is what ships. When an upstream commit changes web behavior, port it to that engine as before. When it changes only CDP code, skip it for the Playwright engine. If the file it changes is already ported under `Engine/Cdp/` or `Engine/Chromium/`, apply the change there too.

## Mobile experimental engine

The port of upstream's `@e2e-dev/mobile-experimental` engine is a separate, opt-in package (`E2E.MobileExperimental`); `E2E.Mobile` stays on `agent-device`. It ports `crates/e2e-mobile-core` as managed C# as `E2E.Desktop` ports `crates/e2e-desktop-napi`: no Rust build, no NAPI binding, and `crates/e2e-mobile-napi` is not ported. The work is split into slices, in this order: engine package and shared driver shell (#4646), Android (#4647), iOS simulators (#4648, continued in #4732 to #4735), iOS devices (#4649), and apksim (#4650). Upstream marks the package experimental; keep that warning in the docs. Skipped in every slice, with no follow-up issue: `crates/e2e-mobile-napi`, and upstream's `e2e init` scan of `e2e.config.ts` for the package (the port has no code configs).

## No engine package loader

`open_session` runs only the built-in engines and the providers the port ships. Upstream's loader of engine packages named by the agent (`default-engine.ts`) is deliberately not ported: loading a .NET assembly by name runs agent-chosen code with the server's authority (COMPATIBILITY.md, issues #2451 and #2532). Skip the tests that need it, name them in the PR report, and do not open a follow-up issue.

## No JUnit reporter

This port does not use JUnit and does not write `junit.xml` of its own. Upstream's `report/junit.ts` (`renderJunitReport`, the `junit` reporter, `JunitReportOptions`) and `report-junit.test.ts` are deliberately not ported (COMPATIBILITY.md, "Not ported"; issue #2816, closed as not planned). Skip them, name them in the PR report, and do not open a follow-up issue. Do not add a `junit` reporter id, a JUnit renderer, JUnit docs, or JUnit tests. When an upstream commit changes the JUnit renderer, skip that part and port the rest. The helpers `JunitReport.ErrorBody`, `SkippedMessage` and `AttachmentBase` stay, since the CTRF reporter shares them. A team that wants JUnit uses its test framework's own logger.

## No shards

This port has no `--shard`, no `e2e merge-reports`, and no `run.shard`, `run.merge`, or `skip.otherShard` in a report. A test framework splits and merges a run itself (COMPATIBILITY.md, "Not ported"; issues #2818 and #2878). When an upstream commit adds or changes shard code, skip that part, port the rest of the commit, and name the skipped part in the PR report. Do not open a follow-up issue for it.

## No build-time compaction of the in-page scripts

This port has no `scripts/compact-in-page.ts`, no `scripts/compact-in-page.test.ts`, and no `.github/filters.yml` or `scripts/ci-plan` entry for it: the port's in-page scripts are C# string constants (in the `src/E2E/Engine/*.cs` and `src/E2E.Electron/InPage/*.cs` files), not TypeScript output, so there is no `dist/in-page/*.js` to compact (e2e-inc/e2e#3041, commit `d825b97`). When an upstream commit adds or changes compaction of the in-page scripts, skip that part, port the rest of the commit, and name the skipped part in the PR report. Do not open a follow-up issue for it.

## No telemetry

This port sends no usage telemetry, and no code, docs, or tests may add it. Upstream's `telemetry/*`, `e2e telemetry`, `e2e feedback`, and the telemetry of the public `run()` and `explore()` are deliberately not ported (COMPATIBILITY.md, "Telemetry"; issue #2520). When an upstream commit adds or changes telemetry (an event, a property, a `telemetry.mdx` row, an `E2E_TELEMETRY_*` variable), skip that part, port the rest of the commit, and name the skipped part in the PR report. Do not open a follow-up issue for it. Do not add an analytics client, a "phone home" request, or a notice either. The AI SDK decision callbacks in `E2E.Decision` and the local `--ai-trace` file are not telemetry and stay.

## No run_code

This port has no `run_code` tool. Upstream's `run_code` (`session-tools/code-parse.ts`, `code-surface.ts`, `run-code.ts`) parses and runs TypeScript test statements with a surface that matches the test API; C# cannot be evaluated without a compiler or scripting host, so the tool, its `LEFT_OUT` reasons, the code surface, and the `mcp-code-parse` tests are deliberately not ported (COMPATIBILITY.md, "MCP server"; issues #749 and #4087, closed as not planned, and #4146) When an upstream commit adds or changes `run_code` or a test that needs it (for example `mcp-session-host.test.ts` "cancels an in-flight run_code call on its signal without breaking later calls or double-counting failures", `cli-session.test.ts` "cancels a wait run_code started before its first await, so close finds no call left running" and "reports the daemon pid when a wedged run_code blocks follow-up commands", and `mcp-step-attachment.test.ts` "queues attached run_code until a cancelled project tool finishes"), skip that part, port the rest, name each skipped test in the PR report, and do not open a follow-up issue. Do not add a `run_code` tool, a parser, or a scripting host.

`app.command` and `app.readyUrl` are removed, and `e2e.config.json` gets no JSON form of `server()` (decided by the owner on issue #4276). A JSON config starts no app: the user starts it for the CLI, and tests start it with `E2EConfig.WithService` and `Define.Server`. Do not add an app-starting key to the JSON config.

## No stepped execution or held-test attach

This port has no `e2e run` command or runner, no step hold, no step socket, and no `open_session {attach}` (COMPATIBILITY.md, "Not ported": stepped execution; issues #2330, #2404 and #2612). A test that needs a held test, a step socket, `--step`, or `--attach` — the `cli-step`, `step-hold`, `step-socket` and `mcp-step-attachment` tests — is skipped: for example `mcp-step-attachment.test.ts` "drives a held test through e2e session with CLI wording and the standalone tools --json shape" and "propagates worker telemetryEnabled from a held test config to attached sessions (positive and negative)". Name each skipped test in the PR report, and do not open a follow-up issue. Do not add a step hold, a step socket, or an attach path. (The recorder-level hold machinery and `Screen.PauseAsync` of #3682 stay; no runner sets a hold.)

## No code configs

Config files are `e2e.config.json`, the same keys as JSON. The CLI, `e2e mcp` and the `e2e session` daemon do not load `e2e.config.ts` or run code from a config file: there is no config-defined engine, no code project tool, and no config that prints, schedules timers, or throws from a timer (COMPATIBILITY.md, "Package map" and "MCP server"). A test that needs config code is skipped or ported in part through a .NET test seam that exercises the same behavior, named `Partial_`, with what it omits in the PR report; for example `cli-session.test.ts` "waits for a retiring daemon before opening on a fresh one" (needs an engine with a slow dispose) and "keeps redacted crash logs intact without leaking late secret writes after an uncaught daemon error" (needs a tool that schedules late console writes and an uncaught timer error). Do not open a follow-up issue; do not add a code-config loader.

## Before you push

- CSharpier owns formatting. Run `dotnet csharpier format .` from the repo root before every commit/push. The Husky.Net pre-push hook runs `dotnet csharpier check .` and blocks unformatted pushes. Do not run `dotnet format whitespace` or a plain `dotnet format`, because their whitespace pass fights CSharpier. Use `dotnet format style` / `dotnet format analyzers` only.
- If the change can affect the agent, run every real-model test: `dotnet test E2E.slnx --filter "TestCategory=RealModel"`. This covers the agent, prompts, cache, replay, the web engine, and the page script. Doc-only and config-only changes skip this step.
- The tests use the GitHub Copilot login (`dotnet run --project src/E2E.Cli -- login github-copilot`). If you cannot log in, say so in your report. Do not skip the tests silently.
- Real-model tests can be flaky. Rerun a failed test once. If it fails twice, treat it as a real failure and report it.
- Run `/code-review` on every PR, including a PR that changes only docs or test names. This rule has no exception for small or docs-only changes.

## Reviewing .NET and C# code

Run the `dotnet-claude-kit:code-review` skill on every C# change. Also check these points. They are the defects that an earlier review of the whole codebase found most often. Upstream parity, the last but one point, wins over the others.

- **Cleanup on failure.** Every browser, Playwright driver, child process, session, and `CancellationTokenSource` must be disposed when a later step throws. Look for a resource created before a call that can throw, with no `try`/`finally` or `catch` that disposes it. Put all disposals in a `finally` so one throw does not skip the next.
- **Child processes.** Read stdout and stderr together. Bound every wait with a timeout. Kill the process tree on timeout and on cancel. Pass arguments with `ArgumentList`. Never build an argument string from outside text.
- **Cancellation.** Pass the caller's `CancellationToken` down. Link it with the session's test-timeout token. A caller cancel must surface as cancellation, not as a timeout error and not as "no result". Do not catch `OperationCanceledException` to return `null`.
- **Waits and caches.** Every network or process wait needs a bound. Do not cache a failed `Lazy<Task>`. Write files through a unique temp name, then move.
- **Secrets.** Text from a provider, a response body, or a user step must go through the redactor before it reaches a message, a log, or a cache file. Do not launch or print a URL from outside text without checking the scheme and cleaning it. Set file modes only on files and directories the code created.
- **Shared state.** A test adapter holds no per-test state in a field of a shared fixture. Keep it in the test's own context or session object. Counters touched by concurrent calls use `Interlocked`.
- **Regex.** Use `\z`, not `$`, when a whole-string match must reject a trailing newline.
- **Upstream parity.** Check each fix against upstream first. If upstream behaves the same on purpose, report it. Do not "fix" it in the port.
- **Modern C#.** Match the file you edit. Use collection expressions, primary constructors, and `field` in new code. Do not rewrite untouched code to modernize it.

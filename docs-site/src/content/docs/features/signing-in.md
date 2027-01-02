---
title: Authentication
description: "Sign in to a model plan with e2e login, save a signed-in test session for later tests, or host sessions in your own .NET test runner."
sidebar:
  label: Authentication
---

## Subscriptions

Run agent steps with a plan you already pay for. Either sign in with `e2e login`, or route steps through a coding agent you already signed into.

| Plan | How to connect | Config `provider` |
| --- | --- | --- |
| ChatGPT Plus or Pro | `e2e login openai` | `chatgpt` |
| GitHub Copilot | `e2e login github-copilot` | `copilot` |
| OpenCode Console (Zen and Go) | `e2e login opencode-console` | `opencode-console` |
| SuperGrok or X Premium+ | `e2e login spacexsi` | `grok` |
| Claude Max or Team | API key from the plan's monthly API credits | `anthropic` |
| Claude Code, Codex, Devin, or Antigravity | [Run steps on your coding agent](/features/acp/) | |

Install the tool, sign in, and list the model ids your login can call. `e2e models` takes the same provider id as `e2e login`:

```bash
dotnet tool install --global E2E.Cli
e2e login github-copilot
e2e models github-copilot
```

Then set the `provider` from the table and one of those ids, or use `Subscriptions.ChatGpt("gpt-6-luna")` in code:

```json
"agents": { "default": { "provider": "copilot", "model": "claude-sonnet-5.5" } }
```

A Claude Pro or Max login cannot serve the agent: Anthropic allows it only in its own apps. To run Claude on a subscription, use GitHub Copilot, [Claude Code](/features/acp/), or an API key from the plan's [monthly API credits](https://support.claude.com/en/articles/17154008-monthly-api-credits-for-max-and-team-plans) (`ANTHROPIC_API_KEY`). Copilot writes model ids with a dot (`claude-sonnet-5.5`), where the Anthropic API uses a dash (`claude-sonnet-5-5`), so take the id from `e2e models github-copilot`.

From a clone of this repo, run the tool with `dotnet run --project src/E2E.Cli -- login github-copilot`.

### Manage logins and CI

- `e2e login openai --device` works without a browser. `e2e login github-copilot` reuses `gh auth token`, or takes `--client-id` of your own OAuth App, and `--enterprise-url` for GitHub Enterprise.
- `spacexai` and `grok` also name the SuperGrok login on `login`, `logout`, and `models`. A login an older release stored under `spacexai` is still read, and stays under that key so that release still finds it.
- The login is stored in `~/.config/e2e/oauth.json`, the file upstream's `npx e2e login` writes, so a login made with either tool serves both. Expired tokens refresh automatically. If the credentials file cannot save a refreshed login (on a full disk, say), the call fails with the reason, and that process keeps using the login instead of losing it.
- In CI, use API keys. `E2E_OAUTH_CREDENTIALS` holding the login file's JSON stands in for the file. `OPENCODE_API_KEY` (a Console service account API key or an OpenCode Go subscription API key) replaces an OpenCode Console login, for the model and for `e2e models opencode-console`.

<a id="saved-sessions" />

## Reuse authenticated sessions

Sign in once, then start other tests signed in. Mark the sign-in test `[E2ESetup("title", Saves = ["admin"])]` instead of `[Test]`. Its body signs in, checks that it worked, and calls `await SaveSessionAsync("admin")` once for each name in `Saves`. Each call is a `session.save` step in the report. Mark a test or a class `[E2ESession("admin")]` to restore that session before the body runs.

```csharp
public sealed class Dashboard : E2ETest
{
    [E2ESetup("authenticate as admin", Saves = ["admin"])]
    public async Task Authenticate()
    {
        var admin = Credentials.User("admin");
        await Screen.NavigateAsync("/login");
        await Screen.GetByLabel("Username").FillAsync(admin.Username);
        await Screen.GetByLabel("Password").FillAsync(admin.Password);
        await Screen.GetByRole("button", "Sign in").TapAsync();
        await Expect.That(Screen).ToHaveURLAsync("/dashboard");
        await SaveSessionAsync("admin");
    }

    [Test]
    [E2ESession("admin")]
    public async Task Opens_the_dashboard_directly()
    {
        await Screen.NavigateAsync("/dashboard");
    }
}
```

## Session rules

- Mark a setup test `[E2ESetup]` with unique session names, and save every name it declares. If a setup fails, the tests that need its session are skipped.
- Restoring a session doesn't open the app: call `Screen.NavigateAsync` on web, or `App.OpenAsync` on mobile, first.
- On web, a session captures cookies, local storage, and IndexedDB, not server state. On local simulators and emulators it captures persisted app data (use dedicated iOS simulators, since the snapshot includes the simulator keychain; see [session storage](/reference/mobile/#session-storage)).
- Sessions last one run, are encrypted on disk with a key held in memory, and are deleted at cleanup when your test project derives an `E2ERunFixture`. An engine without storage support fails with `UNSUPPORTED_CAPABILITY`.

For the setup contract, setup ordering, `[E2ESessions]`, and engine support, see [saved sessions](/reference/config/#saved-sessions).

# BiDi testbed

A standalone test web app (`app/`, a copy of upstream's `apps/bidi-testbed/app`, a zero-dependency Node server) and the suite that drives it through
`BidiTest` (`E2E.Bidi.XUnit.V3`), on Chromium and Firefox. Port of upstream's `apps/bidi-testbed`: one directory per upstream test file and one class
per `describe`.

The server listens on `http://127.0.0.1:4281` and a cross-origin helper on `http://127.0.0.1:4282`; `e2e.config.json` starts both with
`node app/server.mjs`, so both ports must be free. The tests start a real browser, so they are real-model tests
(`[Trait("TestCategory", "RealModel")]`); `Chromium` needs `node` and `npm` on the path once (the chromium-bidi mapper).

```sh
dotnet test apps/BidiTestbed                                  # Chromium (the default)
E2E_BIDI_BROWSER=firefox dotnet test apps/BidiTestbed         # Firefox, through its native BiDi
```

The agent suite needs a model login (`dotnet run --project src/E2E.Cli -- login github-copilot`). .NET-only variables of `Fixtures/TestbedTest.cs`:
`E2E_BIDI_EXECUTABLE_PATH` launches that browser instead of the pinned build the engine downloads, and `E2E_BIDI_NO_SANDBOX=1` adds
`--no-sandbox` for a run as root.

| Directory | Upstream |
| --- | --- |
| `AppPatterns` | `tests/app-patterns.e2e.ts` (the modal-inertness test is skipped until tester-army/e2e#3019 is ported) |
| `AuthSetup` | `tests/auth.setup.e2e.ts` |
| `Components` | `tests/components.e2e.ts` (two tests are skipped until tester-army/e2e#3023 and the srcdoc iframe tap are fixed) |
| `Controls` | `tests/controls.e2e.ts` |
| `CookiesAndSessions` | `tests/cookies-and-sessions.e2e.ts` (`context.create()` is skipped until the harness starts a handle of its own for a second context) |
| `Dialogs` | `tests/dialogs.e2e.ts` |
| `Forms` | `tests/forms.e2e.ts` |
| `FramesAndShadow` | `tests/frames-and-shadow.e2e.ts` |
| `Interactions` | `tests/interactions.e2e.ts` |
| `Keyboard` | `tests/keyboard.e2e.ts` |
| `Navigation` | `tests/navigation.e2e.ts` |
| `SpaAndSession` | `tests/spa-and-session.e2e.ts` (the shadow password mask test is skipped; `context.storage.clear()` is `app.clearState()`, because a test's own context has no storage member) |
| `Tabs` | `tests/tabs.e2e.ts` |
| `Visual` | `tests/visual.e2e.ts` (the screen tree spells a secure field differently, so that test is partial) |
| `TestsAgent/Bidi` | `tests-agent/bidi.e2e.ts` |

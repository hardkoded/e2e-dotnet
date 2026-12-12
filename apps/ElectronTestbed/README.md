# Electron testbed

A small Electron app (`app/`) and the tests that drive it through `ElectronTest` (`Fixture/`, `Controls/`, `Parity/`, `SignIn/`, `Menu/`, `TestsAgent/`). Port of upstream's `apps/electron-testbed`
(`app/` is a copy; `Fixture/` ports `tests/fixture.e2e.ts`, one directory per upstream test file and one class per `describe`).

The tests start the real app, so they are real-model tests (`[Trait("TestCategory", "RealModel")]`). The windows stay hidden unless
`E2E_ELECTRON_HEADED=1`. Install the Electron package once, then run the tests (on Linux under a display, such as `xvfb-run -a`):

```sh
npm install                       # in apps/ElectronTestbed
dotnet test apps/ElectronTestbed
```

| Directory | Upstream |
| --- | --- |
| `Fixture` | `tests/fixture.e2e.ts` |
| `Controls` | `tests/controls.e2e.ts` |
| `Parity` | `tests/parity.e2e.ts` |
| `SignIn` | `tests/sign-in.e2e.ts` |
| `Menu` | `tests/menu.e2e.ts` (the menu bar and native keys, on macOS only; grant Accessibility to the app that starts the tests) |
| `TestsAgent/SignIn` | `tests-agent/sign-in.e2e.ts`, which needs a model login (`dotnet run --project src/E2E.Cli -- login github-copilot`) |

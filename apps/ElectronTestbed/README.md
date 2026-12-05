# Electron testbed

A small Electron app (`app/`) and the tests that drive it through `ElectronTest` (`Fixture/`). Port of upstream's `apps/electron-testbed`
(`app/` is a copy; `Fixture/` ports `tests/fixture.e2e.ts`, one directory per upstream test file and one class per `describe`).

The tests start the real app, so they are real-model tests (`[Trait("TestCategory", "RealModel")]`). The windows stay hidden unless
`E2E_ELECTRON_HEADED=1`. Install the Electron package once, then run the tests (on Linux under a display, such as `xvfb-run -a`):

```sh
npm install                       # in apps/ElectronTestbed
dotnet test apps/ElectronTestbed
```

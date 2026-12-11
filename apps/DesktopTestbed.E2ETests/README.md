# DesktopTestbed tests

The tests that drive [`apps/DesktopTestbed`](../DesktopTestbed) with `DesktopEngine`. They are the port of upstream's `apps/desktop-testbed` suites, laid out as upstream lays them out: each upstream test file is a directory, each `describe` a class, each `it` a test.

| Directory | Upstream | What it runs |
| --- | --- | --- |
| `SignIn` | `tests/sign-in.e2e.ts` | The sign-in form. No model. |
| `Controls` | `tests/controls.e2e.ts` | The Controls window, one test per capability. No model, and no physical input. |
| `Physical` | `tests-physical/physical.e2e.ts` | Double-click, hover, and a tap at a point, with `PhysicalInput`. It moves your pointer. |
| `TestsAgent/SignIn` | `tests-agent/sign-in.e2e.ts` | One `Agent.ActAsync` against the form. Needs a model login. |

The SwiftUI `TaskBoard` suite (`tests-swiftui/taskboard.e2e.ts`) is in [`DesktopTestbed.SwiftUI.E2ETests`](../DesktopTestbed.SwiftUI.E2ETests), and the menu bar `FocusTimer` suite (`tests-menubar/focus-timer.e2e.ts`) in [`DesktopTestbed.MenuBar.E2ETests`](../DesktopTestbed.MenuBar.E2ETests), each its own project because it has its own target.

All tests are in the `RealModel` and `MacOS` categories and are skipped off macOS. The Mac needs Accessibility permission for the process that starts the run, and Screen Recording for screenshots.

```bash
sh apps/DesktopTestbed/scripts/build-macos.sh
dotnet run --project src/E2E.Cli -- login github-copilot        # once, for the agent test
dotnet test apps/DesktopTestbed.E2ETests
```

`E2E_USER_ADA_USERNAME` and `E2E_USER_ADA_PASSWORD` name the account of `Credentials.User("ada")`; the base class declares `ada` / `hunter2`, as upstream's `e2e.config.ts` does.

## .NET-only

`Fixtures/TestbedTest.cs` (the base class, which skips off macOS and declares the credential) and `Fixtures/Frontmost.cs` (the port of upstream's `tests/frontmost.ts`).

## Not run here

These tests were written on Linux and compile there, but they have not run: they need a Mac and the built app. The first run on a Mac may need adjustments.

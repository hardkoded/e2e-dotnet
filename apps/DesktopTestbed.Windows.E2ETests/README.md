# DesktopTestbed Windows tests

The tests that drive the Windows Forms sign-in form of [`apps/DesktopTestbed`](../DesktopTestbed) with `DesktopEngine`. They are the port of upstream's `apps/desktop-testbed/tests-windows` suite, laid out as upstream lays it out: each upstream test file is a directory, each `describe` a class, each `it` a test.

| Directory | Upstream | What it runs |
| --- | --- | --- |
| `TestsWindows/SignIn` | `tests-windows/sign-in.e2e.ts` | The sign-in form and the dialog that disables it. No model. |
| `TestsWindows/Controls` | `tests-windows/controls.e2e.ts` | The Controls window as a screen, one test per capability. No model, and no physical input. |

All tests are in the `RealModel` and `Windows` categories and are skipped off Windows. They need a signed-in, unlocked Windows x64 desktop. The app stays in the background, as upstream's does: no test sets `PhysicalInput`.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File apps/DesktopTestbed/scripts/build-windows.ps1
dotnet test apps/DesktopTestbed.Windows.E2ETests
```

`E2E_USER_ADA_USERNAME` and `E2E_USER_ADA_PASSWORD` name the account of `Credentials.User("ada")`; the base class declares `ada` / `hunter2`, as upstream's `e2e.config.ts` does.

## .NET-only

`Fixtures/TestbedTest.cs` (the base class, which skips off Windows and declares the credential) and `Fixtures/Frontmost.cs` (the port of upstream's `tests-windows/frontmost.ts`).

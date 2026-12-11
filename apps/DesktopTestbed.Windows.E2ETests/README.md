# DesktopTestbed Windows tests

The tests that drive the Windows Forms sign-in form of [`apps/DesktopTestbed`](../DesktopTestbed) with `WinAppEngine`. They are the port of upstream's `apps/desktop-testbed/tests-windows` suite, laid out as upstream lays it out: each upstream test file is a directory, each `describe` a class, each `it` a test.

| Directory | Upstream | What it runs |
| --- | --- | --- |
| `TestsWindows/SignIn` | `tests-windows/sign-in.e2e.ts` | The sign-in form and the dialog that disables it. No model. |

All tests are in the `RealModel` and `Windows` categories and are skipped off Windows. They need a Windows desktop that is unlocked and not in use: keys and clicks go to the window in the foreground. A shell in session 0 (a service, an SSH session) shows no window, and every launch fails with `showed no window`.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File apps/DesktopTestbed/scripts/build-windows.ps1
dotnet test apps/DesktopTestbed.Windows.E2ETests
```

`E2E_USER_ADA_USERNAME` and `E2E_USER_ADA_PASSWORD` name the account of `Credentials.User("ada")`; the base class declares `ada` / `hunter2`, as upstream's `e2e.config.ts` does.

## Differences from upstream

- `Reads_the_form_as_disabled_while_a_dialog_is_open_over_it_and_taps_it_only_once_the_dialog_closes` taps the dialog's OK on the test's own screen, nested in the form's window: the WinApp engine has no screen per window yet, so upstream's `context.waitForScreen` has no counterpart here, and the dialog is also observed as its own window, so the locator is scoped to the nested `dialog` node (#3263).
- `Puts_the_keyboard_in_the_password_field_when_it_is_tapped` presses the key through the window session (`Session.PressAsync`), where upstream uses `desktop.keyboard.press`; `Starts_every_test_from_a_fresh_launch` reads the platform from the config target and the window titles from `Window.ListWindowsAsync`, where upstream reads `desktop.platform` and `desktop.windows()`. The WinApp engine has no `desktop` fixture.
- `Refuses_Control_A_with_the_app_in_the_background_and_sends_nothing` checks every upstream assertion, but the app is not in the background: `WinAppEngine` refuses the combo without `WinAppOptions.PhysicalInput`, as upstream does, yet still brings the window forward for other keys, since it has no background input (#3260).

## .NET-only

`Fixtures/TestbedTest.cs`: the base class, which skips off Windows and declares the credential.

`tests-windows/controls.e2e.ts` is not ported here: it needs a screen per window (#3258).

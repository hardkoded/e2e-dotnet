# DesktopTestbed

The apps the desktop engines are tested against: for the macOS engine (`E2E.Desktop`), a native AppKit sign-in form and a SwiftUI app (TaskBoard); for the Windows engine (`E2E.WinApp`), the Windows Forms sign-in form. The form is upstream's `apps/desktop-testbed/app/macos/main.swift` unchanged: a sign-in form, and a "Controls…" window with one control per engine capability the form does not reach.

## Build

On a Mac with the Xcode command line tools (no Xcode project):

```bash
sh apps/DesktopTestbed/scripts/build-macos.sh   # writes build/SignInForm.app and build/TaskBoard.app under apps/DesktopTestbed
```

The same script also builds `build/TaskBoard.app` from `app/macos-swiftui/TaskBoard.swift`, upstream's SwiftUI app unchanged: the surfaces the AppKit form has none of (sheets, alerts, popovers, a stepper, a toolbar menu, a lazy 200-row list, tabs, and a window with no focusable control). Its tests are in [`DesktopTestbed.SwiftUI.E2ETests`](../DesktopTestbed.SwiftUI.E2ETests).

It also builds `build/FocusTimer.app` from `app/macos-menubar/main.swift`, upstream's menu bar app unchanged: no Dock icon and no window at launch, a status item with a menu and a submenu, and one named by its tooltip that shows a popover with a long list. Its tests are in [`DesktopTestbed.MenuBar.E2ETests`](../DesktopTestbed.MenuBar.E2ETests).

## Windows

`app/windows/SignInForm.cs` is upstream's Windows Forms app unchanged: the sign-in form, a "Controls…" window, and a "Confirm…" dialog that disables the form until it closes, as a modal dialog does. It is written in C# 5, so the C# compiler of .NET Framework 4, which every Windows ships, builds it with no SDK:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File apps/DesktopTestbed/scripts/build-windows.ps1   # writes build/SignInForm.exe
```

Its tests are in [`DesktopTestbed.Windows.E2ETests`](../DesktopTestbed.Windows.E2ETests).

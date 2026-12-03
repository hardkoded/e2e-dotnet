# DesktopTestbed

The apps the macOS desktop engine (`E2E.Desktop`) is tested against: a native AppKit sign-in form, and a SwiftUI app (TaskBoard). The form is upstream's `apps/desktop-testbed/app/macos/main.swift` unchanged: a sign-in form, and a "Controls…" window with one control per engine capability the form does not reach.

## Build

On a Mac with the Xcode command line tools (no Xcode project):

```bash
sh apps/DesktopTestbed/scripts/build-macos.sh   # writes build/SignInForm.app and build/TaskBoard.app under apps/DesktopTestbed
```

The same script also builds `build/TaskBoard.app` from `app/macos-swiftui/TaskBoard.swift`, upstream's SwiftUI app unchanged: the surfaces the AppKit form has none of (sheets, alerts, popovers, a stepper, a toolbar menu, a lazy 200-row list, tabs, and a window with no focusable control). Its tests are in [`DesktopTestbed.SwiftUI.E2ETests`](../DesktopTestbed.SwiftUI.E2ETests).

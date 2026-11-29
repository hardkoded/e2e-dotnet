# DesktopTestbed

A native AppKit sign-in form, the app the macOS desktop engine (`E2E.Desktop`) is tested against. It is upstream's `apps/desktop-testbed/app/macos/main.swift` unchanged: a sign-in form, and a "Controls…" window with one control per engine capability the form does not reach.

## Build

On a Mac with the Xcode command line tools (no Xcode project):

```bash
sh apps/DesktopTestbed/scripts/build-macos.sh   # writes apps/DesktopTestbed/build/SignInForm.app
```

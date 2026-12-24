# MobileBenchmark tests

The tests that drive [`apps/MobileBenchmark`](../MobileBenchmark) with `MobileEngine`. They are the port of upstream's `apps/mobile-benchmark/tests`, laid out as upstream lays them out: each upstream test file is a directory, each `describe` a class, each `it` a test.

| Directory | Upstream | What it runs |
| --- | --- | --- |
| `Controls` | `controls.e2e.ts`, `describe('control inventory')` | The Fields and Gestures sections of the Control Inventory: the label and placeholder queries, fill and clear, the secure field, `PressAsync`, `GetAttributeAsync`, `Device.Keyboard` and `Backspace` on the key echo field, the focus fields (autofocus, `FocusAsync`, `ToBeFocusedAsync`, and `PressAsync` on a disabled field), long press, double tap, `TapAsync(new TapOptions { Count = 3 })`, the fruit list, the tap and swipe pads (`TapAtAsync`, `SwipeAsync`), an ambiguous locator, and the screenshot, restart and `ClearStateAsync` round trip. No model. |
| `Refusals` | `controls.e2e.ts`, `describe('refusals')` | What a device refuses: verbs it never declares, keys the soft keyboard cannot send (`Control+a`, `Escape`, `Tab`), and a missing locator. No model. |
| `DeviceFixture` | `device-fixture.e2e.ts`, `describe('device fixture')` | The `Device` fixture against the Control Inventory's Device section, the Login Form deep link, and the app lifecycle. No model. |
| `Device` | `device.e2e.ts` | The `describe('permission prompt')` class (`PermissionPromptTests`: the OS microphone dialog accepted or dismissed, then granted outside the app) and the tests outside a `describe`: `AllPermissions` granting the microphone with no dialog, and the Sequential Onboarding wizard (the keyboard that covers Continue, `DismissKeyboardAsync`, `IsKeyboardShownAsync`, a tap refused under the keyboard, and lock/unlock). |
| `ScrollTo` | `scroll-to.e2e.ts`, the tests outside a `describe` | `screen.ScrollToAsync` and `locator.ScrollToAsync` on the Huge Virtualized List's 600 rows. No model. |
| `ScrollAndTap` | `scroll-and-tap.e2e.ts`, the tests outside a `describe` | `ScrollUntilVisibleAsync` then `TapAsync` on the Tap After Scroll list's rows, in both directions, checking the app's press header after each tap (iOS). No model. |
| `StackTransitions` | `stack-transitions.e2e.ts`, the tests outside a `describe` | A test tap right after a push reaches the pushed step of Stack Transitions, with and without a navigation bar. No model. |
| `FlowsLists` | `flows-lists.e2e.ts`, the tests outside a `describe` | The scenario flows that scroll, gesture or wait: Infinite Scroll List, Product Catalog, Gestures (long press and swipe; double tap on Android), Sticky Chrome Target (with `ToBeInViewportAsync` and its `ratio` refusal), Async States, the Huge Virtualized List's row 512, and WebView Accessibility (iOS). No model. |
| `LoginForm` | `login-form.e2e.ts`, `describe('login form')` | The Login Form scenario: a malformed email, an unknown account, and sign in then log out (with the iOS save-password sheet). No model. |
| `SwipeKeyboard` | `swipe-keyboard.e2e.ts`, the test outside a `describe` | `locator.SwipeAsync` on the Debounced Search results list while the soft keyboard is up (iOS only). No model. |
| `Flows` | `flows.e2e.ts`, the tests outside a `describe` | The locator-only runs through Text Input Variations, Modal Flow (a native modal page, with the native alert), Bottom Tabs, Error Recovery, Choice Controls and Debounced Search. No model. |
| `Smoke` | `smoke.e2e.ts`, the test outside a `describe` | The home list lists the scenarios and opens Login Form, with the home checks on the one launch. No model. |
| `TestsAgent/Scenarios` | `tests-agent/scenarios.e2e.ts`, the tests outside a `describe` | `Agent.ActAsync` against every scenario of the app, one step each, with the catalog description as the goal; the success message decides the test. Real model. The `live` category is upstream's `live` tag (an act that cannot replay whole). `TestsAgentTest` is `e2e.agent.config.ts` (model, `maxSteps` 80, `judgmentTimeout`, the context), and `Simulators` holds the iOS simulator helpers (`setSimulatorLocale`, `seedReceiptPhoto`, `datedReceipt`). |
| `CapturedSnapshots` | `tests-capture/snapshots.e2e.ts`, `describe('ios')` and `describe('android')` | `IosTests` and `AndroidTests`: the raw snapshot of the home list and of each scenario's first screen, written to `tests/E2E.Mobile.Tests/Fixtures/snapshots/`. Hand-run, so every test is `[Explicit]`. `SwiftUIBar/` is upstream's `tests-capture/swiftui-bar` fixture (`capture.sh <simulator-udid>`). No model. |

All tests are in the `RealModel` and `Device` categories, so `TestCategory!=RealModel` skips them, and the main CI job does too. The `mobile` workflow (`.github/workflows/mobile.yml`) runs them, all but the hand-run `CapturedSnapshots` and the model-driven `TestsAgent`, on an iOS simulator and an Android emulator, as upstream's `mobile` workflow runs its deterministic suite. The agentic replay is not there yet. They need a booted simulator or emulator and the app's build; see [`samples/MobileApp.E2ETests`](../../samples/MobileApp.E2ETests/README.md) for the prerequisites and `E2E_MOBILE_*` variables.

```bash
dotnet build apps/MobileBenchmark -f net11.0-ios -r iossimulator-arm64
dotnet test apps/MobileBenchmark.E2ETests
```

## Not ported yet

The app has the Fields (name, passphrase, key echo and focus fields) and Gestures sections of one scenario. The rest of upstream's mobile benchmark app and suites (`tests-agent`) are tracked in the follow-up issues linked from the pull request.

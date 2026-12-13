# MobileBenchmark tests

The tests that drive [`apps/MobileBenchmark`](../MobileBenchmark) with `MobileEngine`. They are the port of upstream's `apps/mobile-benchmark/tests`, laid out as upstream lays them out: each upstream test file is a directory, each `describe` a class, each `it` a test.

| Directory | Upstream | What it runs |
| --- | --- | --- |
| `Controls` | `controls.e2e.ts`, `describe('control inventory')` | The Fields and Gestures sections of the Control Inventory: the label and placeholder queries, fill and clear, the secure field, `PressAsync`, `GetAttributeAsync`, `Device.Keyboard` and `Backspace` on the key echo field, the focus fields (autofocus, `FocusAsync`, `ToBeFocusedAsync`, and `PressAsync` on a disabled field), long press, double tap, and `TapAsync(new TapOptions { Count = 3 })`. No model. |
| `Refusals` | `controls.e2e.ts`, `describe('refusals')` | What a device refuses: verbs it never declares, keys the soft keyboard cannot send (`Control+a`, `Escape`, `Tab`), and a missing locator. No model. |
| `DeviceFixture` | `device-fixture.e2e.ts`, `describe('device fixture')` | The `Device` fixture against the Control Inventory's Device section, the Login Form deep link, and the app lifecycle. No model. |
| `Device` | `device.e2e.ts`, the tests outside a `describe` | The Sequential Onboarding wizard: the keyboard that covers Continue, `DismissKeyboardAsync`, `IsKeyboardShownAsync`, a tap refused under the keyboard, and lock/unlock. No model. |
| `ScrollTo` | `scroll-to.e2e.ts`, the tests outside a `describe` | `screen.ScrollToAsync` and `locator.ScrollToAsync` on the Huge Virtualized List's 600 rows. No model. |
| `LoginForm` | `login-form.e2e.ts`, `describe('login form')` | The Login Form scenario: a malformed email, an unknown account, and sign in then log out (with the iOS save-password sheet). No model. |
| `Smoke` | `smoke.e2e.ts`, the test outside a `describe` | The home list lists the scenarios and opens Login Form, with the home checks on the one launch. No model. |

All tests are in the `RealModel` and `Device` categories, so `TestCategory!=RealModel` skips them, and CI does too. They need a booted simulator or emulator and the app's build; see [`samples/MobileApp.E2ETests`](../../samples/MobileApp.E2ETests/README.md) for the prerequisites and `E2E_MOBILE_*` variables.

```bash
dotnet build apps/MobileBenchmark -f net11.0-ios -r iossimulator-arm64
dotnet test apps/MobileBenchmark.E2ETests
```

## Not ported yet

The app has fifteen scenarios: Control Inventory's Fields, Toggles, Gestures and Device sections, Gestures as its own scenario, Login Form, Sequential Onboarding, Huge Virtualized List, and the Infinite Scroll List, Modal Flow, Bottom Tabs, Text Input Variations, Async States, Debounced Search, Sticky Chrome Target, Product Catalog, Error Recovery and Choice Controls scenarios. Only some of them have tests so far; the flow suites that drive the rest (`flows`, `flows-lists`, and `swipe-keyboard`) and the `tests-agent` and `tests-capture` suites are tracked in #3453 and its follow-ups, the scenarios the app does not have yet in #3513, #3514 and #3515, and running these tests on a simulator and an emulator in CI in #3516.

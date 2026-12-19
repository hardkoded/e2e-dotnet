# MobileBenchmark

The .NET MAUI counterpart of upstream's `apps/mobile-benchmark`, which is a React Native app. It holds twenty-three scenarios so far (twenty-five with the two iOS-only Apple Pay ones), Control Inventory, Login Form, Sequential Onboarding (a signup wizard whose auto-focused field keeps the keyboard over Continue), Modal Flow (a native modal page, then a native alert), Bottom Tabs (a Shell `TabBar` of three tabs, the action on the last), Text Input Variations (username, secure PIN and multiline notes unlock Submit), Debounced Search (a debounced field, a delayed fetch, `result-<name>` rows), Error Recovery (a failed first load, a retry, a delete behind a native modal page), Choice Controls (a size group, toppings, a switch and a notes field whose keyboard gates Place order), Infinite Scroll List, Product Catalog, Gestures, Sticky Chrome Target, Async States, WebView Accessibility (an HTML page in a `WebView` that reports the applied coupon through an `app://coupon-applied` navigation, MAUI's stand-in for `postMessage`), Permission Prompt (the microphone request and its OS dialog, `request-permission`, `denied-banner`, `success-message`), Photo Picker (`MediaPicker`, `choose-photo`), Apple Pay and Apple Pay Billing Address (iOS only: the PassKit sheet through `ApplePayLab`, upstream's `modules/apple-pay-lab`, with the `merchant.dev.e2e.benchmark` entitlement; the billing scenario echoes `billing-zip`), and Broken Accessibility, Vision Only, Flattened Registration Form and Flattened Login (the four that defeat the accessibility tree, below), Huge Virtualized List (600 rows, `huge-list` and `row-N`, of which only those near the viewport are in the tree), and Tap After Scroll (a 100-row list, `scroll-tap-list` and `row-N`, under a fixed header, `scroll-tap-last-pressed` and `scroll-tap-press-count`; not a hard surface) (reachable by the `e2e-benchmark://<scenario-slug>` deep link). Of Control Inventory it has four sections: Fields (the name field, `name-input` and `name-echo`, and the focus fields behind "Show focus fields": `autofocus-input`, `second-input`, the disabled `locked-input` and `focus-status`), Gestures (a "Hold me" target, a "Double-tap me" target, `gesture-status`, `tap-count`, the 240 by 100 "Tap pad" with `pad-status`, the "Swipe pad" with `swipe-status`, and the three-row `fruit-list`), and Device (the color scheme, the orientation, the network, a location read, and a biometric prompt's outcome). Its tests are in [`MobileBenchmark.E2ETests`](../MobileBenchmark.E2ETests).

The bundle id and package are `dev.e2e.benchmark`, as upstream's. The home list shows a scenario as a row labeled `<name>. <description>`, and a test opens one by that label.

Build it as [`samples/MobileApp`](../../samples/MobileApp/README.md) is built:

```bash
dotnet build apps/MobileBenchmark -f net11.0-ios -r iossimulator-arm64
```

## The accessibility-defeating scenarios

Broken Accessibility, Vision Only, Flattened Registration Form and Flattened Login have no `AutomationId` and no `SemanticProperties`, as upstream's have no `testID`, and tell the flow on screen only. Upstream merges or hides the tree with `accessible={true}` and `importantForAccessibility="no-hide-descendants"`. MAUI has no such property, so `AccessibilityStacks.cs` adds two layouts and a handler mapping for them:

| Layout | Upstream | iOS | Android |
| --- | --- | --- | --- |
| `MergedStack` | `accessible={true}` | `IsAccessibilityElement = true` on the view, so its subviews leave the tree | `Focusable = true` and `ImportantForAccessibility.Yes`, one TalkBack stop |
| `HiddenStack` | `accessibilityElementsHidden` and `importantForAccessibility="no-hide-descendants"` | `AccessibilityElementsHidden = true` | `ImportantForAccessibility.NoHideDescendants` |

The mapping is not verified on a device or emulator (no simulator or net11 SDK in the agent environment). `MobileEngine` reads the app's visual tree through DevFlow, not the operating system's accessibility tree, so the snapshot of these screens still lists their labels and entries. Only a driver that reads the operating system's tree sees them merged or hidden. The difference is accepted and documented in [COMPATIBILITY.md](../../COMPATIBILITY.md#maui-devflow-not-in-upstream) (#3574); the mapping itself is checked with #3516.

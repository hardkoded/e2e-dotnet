# MobileBenchmark

The .NET MAUI counterpart of upstream's `apps/mobile-benchmark`, which is a React Native app. It holds sixteen scenarios so far, Control Inventory, Login Form, Sequential Onboarding (a signup wizard whose auto-focused field keeps the keyboard over Continue), Modal Flow (a modal, then a native alert), Bottom Tabs (three tabs, the action on the last), Text Input Variations (username, secure PIN and multiline notes unlock Submit), Debounced Search (a debounced field, a delayed fetch, `result-<name>` rows), Error Recovery (a failed first load, a retry, a delete behind a confirm), Choice Controls (a size group, toppings, a switch and a notes field whose keyboard gates Place order), Infinite Scroll List, Product Catalog, Gestures, Sticky Chrome Target, Async States, WebView Accessibility (an HTML page in a `WebView` that reports the applied coupon through an `app://coupon-applied` navigation, MAUI's stand-in for `postMessage`), and Huge Virtualized List (600 rows, `huge-list` and `row-N`, of which only those near the viewport are in the tree) (reachable by the `e2e-benchmark://<scenario-slug>` deep link). Of Control Inventory it has four sections: Fields (the name field, `name-input` and `name-echo`, and the focus fields behind "Show focus fields": `autofocus-input`, `second-input`, the disabled `locked-input` and `focus-status`), Gestures (a "Hold me" target, a "Double-tap me" target, `gesture-status`, `tap-count`, the 240 by 100 "Tap pad" with `pad-status`, the "Swipe pad" with `swipe-status`, and the three-row `fruit-list`), and Device (the color scheme, the orientation, the network, a location read, and a biometric prompt's outcome). Its tests are in [`MobileBenchmark.E2ETests`](../MobileBenchmark.E2ETests).

The bundle id and package are `dev.e2e.benchmark`, as upstream's. The home list shows a scenario as a row labeled `<name>. <description>`, and a test opens one by that label.

Build it as [`samples/MobileApp`](../../samples/MobileApp/README.md) is built:

```bash
dotnet build apps/MobileBenchmark -f net11.0-ios -r iossimulator-arm64
```

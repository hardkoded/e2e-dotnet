# MobileBenchmark

The .NET MAUI counterpart of upstream's `apps/mobile-benchmark`, which is a React Native app. It holds fifteen scenarios so far, Control Inventory, Login Form, Sequential Onboarding (a signup wizard whose auto-focused field keeps the keyboard over Continue), Huge Virtualized List (600 rows, `huge-list` and `row-N`, of which only those near the viewport are in the tree), Infinite Scroll List, Modal Flow (a modal over a native alert), Bottom Tabs, Text Input Variations, Gestures (the standalone long-press, swipe-left, double-tap sequence), Async States (a load, a pull to refresh, and a transient toast), Debounced Search, Sticky Chrome Target, Product Catalog, Error Recovery, and Choice Controls (reachable by the `e2e-benchmark://<scenario-slug>` deep link). The scenarios that drive a native surface outside the app's own tree (Apple Pay, Stripe's PaymentSheet, the photo picker, the permission prompt), that defeat the accessibility tree on purpose (Broken Accessibility, Vision Only, the flattened forms), and the WebView one are not ported yet; see the follow-up issues on the pull request that added the fifteen. Of Control Inventory it has four sections: Fields (the name field, `name-input` and `name-echo`, and the focus fields behind "Show focus fields": `autofocus-input`, `second-input`, the disabled `locked-input` and `focus-status`), Toggles (the Wi-Fi switch `wifi-switch` and `wifi-status`, the newsletter checkbox and `newsletter-status`, and the size radios), Gestures (a "Hold me" target, a "Double-tap me" target, `gesture-status`, and `tap-count`), and Device (the color scheme, the orientation, the network, a location read, and a biometric prompt's outcome). Its tests are in [`MobileBenchmark.E2ETests`](../MobileBenchmark.E2ETests).

The bundle id and package are `dev.e2e.benchmark`, as upstream's. The home list shows a scenario as a row labeled `<name>. <description>`, two compact columns of them so every scenario fits on screen, and a test opens one by that label.

The [`mobile` workflow](../../.github/workflows/mobile.yml) builds the app for Android on a Linux runner and for iOS on a macOS runner when the app or its tests change. It does not run the tests on a device yet.

Build it as [`samples/MobileApp`](../../samples/MobileApp/README.md) is built:

```bash
dotnet build apps/MobileBenchmark -f net11.0-ios -r iossimulator-arm64
```

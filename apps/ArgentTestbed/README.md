# Argent Cloud testbed

The SwiftUI `HelloApp` and the tests that run it on an [Argent Cloud](https://argent.swmansion.com) simulator with `E2E.Argent.Mobile`. It ports upstream's `apps/argent-testbed` (`hello.e2e.ts`) and `examples/with-swiftui`'s `HelloApp`. The three tests are in `Hello/HelloTests.cs`: they show the greeting form, ask for a name when the field is empty, and greet the name you type. They use locators only, no model.

They are `RealModel` and `Device` tests: they lease a hosted machine, so `dotnet test E2E.slnx --filter "TestCategory!=RealModel"` skips them.

## Run

You need an Argent Cloud API key, Node 22.12 or newer, and a Mac with Xcode to build the app (the run itself needs no Xcode, and works on Apple silicon macOS or Linux).

```bash
(cd apps/ArgentTestbed && xcodebuild build -project HelloApp.xcodeproj -scheme HelloApp -sdk iphonesimulator \
  -destination 'generic/platform=iOS Simulator' -derivedDataPath build CODE_SIGNING_ALLOWED=NO -quiet)
ARGENT_CLOUD_API_KEY=... dotnet test apps/ArgentTestbed
```

`ArgentTestbedTest` gives `MobileAppTest` an `ArgentDevices` provider and shares one engine, so one machine serves the run. See the [Argent Cloud guide](../../docs-site/src/content/docs/integrations/argent.mdx).

The bundled fonts use the SIL Open Font License (`HelloApp/Fonts/OFL.txt`).

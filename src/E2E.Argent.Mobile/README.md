# E2E.Argent.Mobile

[Argent Cloud](https://argent.swmansion.com) hosted iOS simulators for [`E2E.Mobile`](https://www.nuget.org/packages/E2E.Mobile), part of the community .NET port of the [e2e](https://github.com/e2e-inc/e2e) agentic testing framework. It ports upstream's `@e2e-dev/argent-cloud`. Not an official TesterArmy product.

```
dotnet add package E2E.Argent.Mobile
```

`ArgentDevices` (upstream's `argent()`) leases one Argent Cloud machine and iOS simulator per worker slot, installs your build, and releases the machine when the run ends. Pass it as `MobileOptions.Provider`:

```csharp
using E2E.Argent.Mobile;
using E2E.Mobile;

var options = new MobileOptions
{
    Platform = MobilePlatform.Ios,
    Provider = new ArgentDevices(),
    App = new MobileAppDeclaration { BundleId = "dev.e2e.examples.swiftui", AppPath = "build/HelloApp.app" },
};
```

Set `ARGENT_CLOUD_API_KEY` in the environment that starts the tests. The provider drives Argent Cloud through `argent-cloud`, which it installs from npm at the version it is tested with (set `ARGENT_CLOUD_BIN`, or `ArgentDevicesOptions.ArgentCloud`, to use another one). It runs on Apple silicon Macs and on Linux (x86_64 or arm64, glibc 2.35 or later), needs Node 22.12 or newer, and needs no Xcode. It does not run on Windows.

`argent-cloud` is proprietary software of Software Mansion, licensed only for use with Argent and Argent Cloud. This package is Apache-2.0.

Options: `Device` (a simulator name), `AcquireTimeout` (seconds, default 600), `ReversePorts` (local ports the simulator reaches), `ArgentCloud` (path to an `argent-cloud` executable). Not verified against a live account.

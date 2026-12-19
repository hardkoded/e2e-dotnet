# E2E.TestMu.Mobile

TestMu AI real and virtual mobile devices for [`E2E.Mobile`](https://www.nuget.org/packages/E2E.Mobile), part of the community .NET port of the [e2e](https://github.com/e2e-inc/e2e) agentic testing framework. It ports the device half of upstream's `@e2e-dev/testmu`. Not an official TesterArmy product.

```
dotnet add package E2E.TestMu.Mobile
```

`TestMuDevices` (upstream's `testmu()`) leases one TestMu AI Android emulator, iOS simulator, or real device per worker slot and drives it through an agent-device daemon, with agent-device's `@agent-device/testmu` plugin. Pass it as `MobileOptions.Provider`:

```csharp
using E2E.Mobile;
using E2E.TestMu.Mobile;

var options = new MobileOptions
{
    Platform = MobilePlatform.Android,
    Provider = new TestMuDevices(new TestMuDevicesOptions
    {
        Device = "Galaxy S22 Ultra 5G",
        OsVersion = "14",
        App = "https://example.com/app.apk", // an lt:// id, an https URL, or a local path
    }),
    App = new MobileAppDeclaration { BundleId = "com.example.app" },
};
```

Set `LT_USERNAME` and `LT_ACCESS_KEY` (or `TESTMU_USERNAME` and `TESTMU_ACCESS_KEY`) in the environment that starts the tests. The plugin is installed from the npm registry for each lease, so the runner needs Node 22.12 or newer. An attempt that records video links TestMu AI's recording of the session.

The package also holds a .NET-only preview: an Appium client (an `IDeviceClient`) for TestMu AI devices. `TestMuDevices` does not use it, and it cannot observe a screen yet.

See the [repository](https://github.com/hardkoded/e2e-dotnet) and its `COMPATIBILITY.md` for what differs from upstream.

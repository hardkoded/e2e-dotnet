# E2E.Revyl.Mobile

[Revyl](https://revyl.com) hosted iOS simulators and Android emulators for [`E2E.Mobile`](https://www.nuget.org/packages/E2E.Mobile), part of the community .NET port of the [e2e](https://github.com/e2e-inc/e2e) agentic testing framework. It ports the root entry of `@e2e-dev/revyl` (`revyl()`); hosted Chrome is in `E2E.Revyl`. Not an official TesterArmy product.

```
dotnet add package E2E.Revyl.Mobile
```

`RevylDevices` is an `IDeviceProvider` for `MobileOptions.Provider`. It leases one Revyl iOS simulator or Android emulator for each worker slot through agent-device's `@agent-device/revyl` plugin, installs `App` (an `https` URL), or, without `App`, the target's `App.AppPath`, and ends the session when the run ends.

```csharp
using E2E.Mobile;
using E2E.Revyl.Mobile;

var options = new MobileOptions
{
    Platform = MobilePlatform.Android,
    Provider = new RevylDevices(new RevylDevicesOptions { App = "https://builds.example.com/app.apk", Device = "Pixel 7" }),
    App = new MobileAppDeclaration { BundleId = "com.example.app" },
};
```

| Option | Default | Purpose |
| --- | --- | --- |
| `App` | null | `https` URL of the build, without credentials. Null installs the target's `App.AppPath`. |
| `Device` | required | Device model as Revyl lists it: `iPhone 17 Pro Max`, `Pixel 7`. |
| `OsVersion` | Revyl's default | OS version as Revyl lists it: `iOS 27.0`, `Android 14`. |

Needs Node 22.12 or newer and access to the npm registry, which provides the plugin. Not checked against a live Revyl account.

# E2E.Revyl

[Revyl](https://revyl.com) hosted Chrome for [`E2E`](https://www.nuget.org/packages/E2E), part of the community .NET port of the [e2e](https://github.com/tester-army/e2e) agentic testing framework. It ports `@e2e-dev/revyl`: `RevylDevices` (`revyl()`), hosted iOS simulators and Android emulators for the mobile engine, and `RevylBrowsers` (`revylBrowsers()`), hosted Chrome for the web engine. Not an official TesterArmy product.

```
dotnet add package E2E.Revyl
```

`RevylBrowsers` starts a Revyl web session for each test attempt and attaches the web engine to its Chrome over CDP.

```csharp
using E2E.Engine;
using E2E.Revyl;

var options = new WebEngineOptions
{
    Browser = new RevylBrowsers(new RevylBrowsersOptions { App = "<Revyl Web app id>", Url = "https://staging.example.com" }),
    Viewport = null,
};
```

Create a Web app in Revyl, for example with `revyl app create --name "My site" --platform web`, and pass its id as `App`. Set `REVYL_API_KEY` in the environment that starts the tests, and `REVYL_API_URL` to reach another Revyl backend.

| Option | Default | Meaning |
| --- | --- | --- |
| `App` | required | Id of the Revyl Web app the sessions run under. |
| `Url` | required | `http(s)` URL each session opens on, without credentials in it. Revyl must be able to load it. |
| `Viewport` | 1280 by 800 | CSS pixels, 320 to 3840 by 240 to 2160. The browser keeps it for the whole session. Set the web engine's `Viewport = null`. |
| `IdleTimeoutSeconds` | `600` | Seconds without activity before Revyl ends a session the run left open, at least 60. |

Limits: every attempt starts a new session on one browser context; the CDP URL works once, so a dropped connection fails the attempt; downloads are unavailable; the site must be reachable from Revyl's network. An attempt that records video gets Revyl's own recording as `video/recording.mp4`, and stopping it ends the session. When the run ends, the sweep stops the sessions of workers that died.

## Mobile devices

`RevylDevices` is an `IDeviceProvider` for `MobileOptions.Provider`. It leases one Revyl iOS simulator or Android emulator for each worker slot through agent-device's `@agent-device/revyl` plugin, installs `App` (an `https` URL), or, without `App`, the target's `App.AppPath`, and ends the session when the run ends.

```csharp
using E2E.Mobile;
using E2E.Revyl;

var options = new MobileOptions
{
    Platform = MobilePlatform.Android,
    Provider = new RevylDevices(new RevylDevicesOptions { App = "https://builds.example.com/app.apk", Device = "Pixel 7" }),
    App = new MobileApp { BundleId = "com.example.app" },
};
```

| Option | Default | Purpose |
| --- | --- | --- |
| `App` | null | `https` URL of the build, without credentials. Null installs the target's `App.AppPath`. |
| `Device` | required | Device model as Revyl lists it: `iPhone 17 Pro Max`, `Pixel 7`. |
| `OsVersion` | Revyl's default | OS version as Revyl lists it: `iOS 27.0`, `Android 14`. |

Needs Node 22.12 or newer and access to the npm registry, which provides the plugin. Not checked against a live Revyl account.

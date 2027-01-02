# Mobile tests

iOS and Android apps run on `MobileEngine` (project `E2E.Mobile`). `MobileEngine.Create(options)` returns `Engine<MobileResource>`, upstream's `mobile(options)`; core opens it through `Prepare` and `Start`, one device per worker, and a handle's `Extend` adds the `Device` members on `context` and as the deprecated `device` alias, the `MobileMetadata`, the app's builds, the screen's viewport and selector, and the keyboard's `IsShownAsync`. The test base classes (`MobileAppTest`), `e2e mcp`, `e2e explore`, and `e2e doctor` run this engine. The engine drives a simulator or emulator through [agent-device](https://github.com/callstack/agent-device). It needs Node 22.12 or newer. [`samples/MobileApp.E2ETests`](https://github.com/hardkoded/e2e-dotnet/tree/main/samples/MobileApp.E2ETests) is a complete, working example with a MAUI app to drive. Read its README for the full steps.

Run `e2e doctor` to check the setup: agent-device, Xcode or the Android SDK, each device the target names, and the `AppPath` build (on iOS, a `.app` bundle's `Info.plist` must be a simulator build, for a target that drives simulators, that matches `BundleId` (a dotted one by `CFBundleIdentifier`, any other by display name, else bundle name, ignoring case); without `AppPath`, that the `BundleId` is installed when one device is booted). With a device provider it reports only `device`, as `skip`. When a running local agent-device daemon is of another version than the client, `daemon-version` (or `attach-session` with `AGENT_DEVICE_SESSION` set) fails and names both versions: set `AGENT_DEVICE_STATE_DIR` to a separate directory (and unset `AGENT_DEVICE_SESSION`) for `e2e doctor` and the tests, so the other daemon keeps running. A blank `Device` name is `INVALID_CONFIG`.

## Contents

- The fixture
- Test ids by framework
- A test
- Roles
- Visibility
- Coordinates
- Device controls
- Choosing a device
- Run the app in another language
- Video
- A MAUI app with DevFlow
- Known limits
- Transition waits
- Scrolling
- Mobile experimental (`E2E.MobileExperimental`)

## The fixture

Install `E2E.Mobile.NUnit` (or `E2E.Mobile.XUnit.V3` or `E2E.Mobile.TUnit`) and derive from its `MobileAppTest`. The app comes from `e2e.config.json`. The `agents`, `cache`, and timeout settings come from the same file.

```json
{
  "targets": [
    {
      "platform": "ios",
      "app": {
        "bundleId": "dev.hardkoded.e2e.mobileapp",
        "appPath": "../MobileApp/bin/Debug/net11.0-ios/iossimulator-arm64/MobileApp.app"
      }
    }
  ]
}
```

```csharp
using E2E.Mobile.NUnit;

public sealed class GreetingTests : MobileAppTest
{
    [Test]
    public async Task Shows_the_greeting_form() =>
        await Expect.That(Screen.GetByText("Say hello")).ToBeVisibleAsync();
}
```

With TUnit, import `E2E.Mobile.TUnit` and write the same test with TUnit's `[Test]`:

```csharp
using E2E;
using E2E.Mobile.TUnit;

public sealed class GreetingTests : MobileAppTest
{
    [Test]
    public async Task Shows_the_greeting_form() =>
        await Expect.That(Screen.GetByText("Say hello")).ToBeVisibleAsync();
}
```

- A device target takes `app.bundleId` and `app.appPath`, not `app.url`. A web target takes only `app.url`. The `appPath` is relative to the folder of `e2e.config.json`. `app.launchArguments` (an array of strings, or an object of argument name to value: see "Run the app in another language") and `app.permissions` (permission name to `grant`, `deny`, or `reset`, for example `{ "camera": "grant" }`) ride every fresh launch of the app: the arguments reach the app process (iOS) or `am start` (Android), and the permissions are set before the launch, so no system prompt appears. `Context.Storage.ClearAsync()` resets the permissions with the data (on an iOS simulator too; a local or Limrun one keeps the notification permission, and a runtime or provider that cannot reset them keeps them all), and the next `App.OpenAsync()` applies the configured permissions again. `"permissions": "all"` grants every permission the platform can set, in place of the map, as one agent-device `all` grant before each fresh launch (Android: each runtime permission the app's manifest declares; an iOS simulator: each privacy service the runtime can set; accept notifications with `MobileContext.AlertAsync`); `new MobileAppOpenOptions { Restart = true, AllPermissions = true }` does the same for one `App.OpenAsync`. A permission name the device does not know is `INVALID_CONFIG`, naming the nearest one. `identity` and `environment` key the replay cache (topic `setup`). `app.linkBase` (`https://shop.example.com` or a bare scheme such as `shopapp://`, with no query or fragment) makes `Screen.NavigateAsync("/orders/42")` open `shopapp://orders/42` in the pinned app; an absolute link opens as given, a `file:`, `data:`, `javascript:`, `view-source:`, `blob:`, `filesystem:`, `intent:`, or `content:` link is `POLICY_DENIED`, and a path without `linkBase` is `APP_URL_REQUIRED`. A bad `linkBase` is `INVALID_CONFIG` at load.
- `MobileContext.SetPermissionAsync` changes one permission for the pinned app, before its launch. It takes the enums (`DevicePermission`, `PermissionState`), or the wire names as strings (`SetPermissionAsync("camera", "grant")`), for a name read from outside the code. A name or state the device does not set is `INVALID_ARGUMENT` before any device command: a misspelled name names the one it means (`"camra"` gives `did you mean "camera"?`), and a `null` name or state is `undefined`.
- A target with an `appPath` and no `bundleId` has no app to launch (unless a device provider installed the build and supplied its identity) until `App.Members<MobileApp>().InstallAsync()` installs its build. Before that, `App.OpenAsync()`, `App.RestartAsync()`, and `Context.Storage.ClearAsync()` fail with `UNSUPPORTED_CAPABILITY`. `App.Members<MobileApp>().InstallAsync()` with no path and no `appPath` fails with `APP_NOT_OPEN` (the engine's `INVALID_STATE`, which a test's fixture reports under that code), and so does `Reinstall` with no `App` passed and no app pinned. Relative paths resolve against the project root. A path passed to `App.Members<MobileApp>().InstallAsync(path)` that is empty or blank, or has nothing at it on the machine running e2e, fails with `INVALID_ARGUMENT` before any device command. With a remote agent-device daemon from a device provider, a path absolute on the runner can also name a build on that daemon: the daemon checks it on its own filesystem and reports the install error if the build is missing. `App.OpenAsync()`, `App.RestartAsync()`, `Context.Storage.ClearAsync()`, `Screen.NavigateAsync()`, and `MobileContext.SetPermissionAsync()` into an app agent-device reports as not installed fail with `TEST_SETUP_FAILED`, naming the app. Check the bundle id or package name, then install the build with `App.Members<MobileApp>().InstallAsync(path)`, or set the target's `appPath` and call `App.Members<MobileApp>().InstallAsync()`. A missing dotted iOS bundle id that agent-device launches without an install check (an iOS simulator with no permission to set, a physical iPhone without `Restart = true`) and an Android deep link opened through `Screen.NavigateAsync` bound to a missing package stay `ENGINE_FAILURE`; the `open_app` agent tool reports a missing app the model named as `INVALID_ARGUMENT`. `App.OpenAsync()` and the `open_app` agent tool return once the launched app's accessibility tree is readable: they take an initial accessibility snapshot within the launch budget (the call's `Timeout`, or 10 seconds for `App.OpenAsync()` and the agent tool), retrying transient startup errors and a deferred sparse capture. Repeated not-running errors stop retrying after 10 seconds, so a crashing app fails promptly, and an app whose screen cannot be read in time fails with `ENGINE_FAILURE`.
- `MobileAppTest` installs the build once per device (`App.Members<MobileApp>().InstallAsync()`), launches the app fresh before each test, gives the agent `MobileTools`, and sets the step timeout to 90 seconds. A device target has no URL, so `App.OpenAsync()` takes no path unless the target declares `app.linkBase`: it launches the pinned app fresh, and `MobileAppTest` already does that before each test. `app.linkBase` lets `Screen.NavigateAsync(path)` and the agent's `navigate` tool open a path as a link. When the test has not launched the pinned app yet, the link starts it fresh, with the target's permissions, so the app can build the screens behind the linked one. A target with launch arguments launches the app first and then opens the link. The agent's `navigate` opens web URLs and links on the base's scheme only, and any other scheme or a link with credentials is `POLICY_DENIED`. A test's `Screen.NavigateAsync(url, new MobileNavigateOptions { App = "com.example.other" })` opens the link into another app than the pinned one, takes a deep link of any scheme but a refused one (`file:`, `data:`, `javascript:`, `view-source:`, `blob:`, `filesystem:`, `intent:`, `content:`), and refuses any other option as `INVALID_ARGUMENT`. The agent's `navigate` stays locked to web URLs and the base's scheme.
- A `MobileAppTest` runs the engine its `CreateEngineDefinition()` returns, and its `CreateEngine()` is sealed. To replace the engine, override `CreateEngineDefinition()` with a `MobileEngine.Create(...)` result; a base class that shares one engine across tests also overrides `AgentTools` with `MobileTools.Create` over that engine.
- To set a value in code, override `AppId`, `AppPath`, or `Platform`. Override `CreateMobileOptions(IDeviceProvider?)` to change the `MobileOptions`. To run parallel test fixtures on several local simulators or emulators, set `Devices` to the pool (with `Device = null`), leave `E2E_MOBILE_DEVICE` unset, and let the test framework parallelize: each concurrently running test leases its own device from the pool, waits while every device is in use, gets its own agent-device session, and gives the device back when the test ends. A coordinator-leased device another agent-device session holds is swapped for the next free pool entry when one is free. A start that fails before its session opens stops what prepare was doing, closes what it warmed, and gives the device back after cleanup, within the 30-second cleanup budget. A hosted provider's run still shares one leased device.
- Session storage: `Context.Storage.GetAsync()`, `SetAsync`, `[E2ESetup]` and `[E2ESession]` read and replace the app's persisted data on a local iOS simulator (macOS only: app container, App Groups, preferences, and the whole simulator keychain), a local Android emulator or device (user 0, `/data/data/<package>` through `run-as` or root; `lib` stays), and a leased device whose `IDeviceProvider.Storage` (`GetAsync`, `SetAsync`, `ClearAsync`) is set. The target needs a reverse-DNS `app.bundleId`, installed on each worker device before the restore. A physical iOS device, a non-macOS iOS host, a remote daemon (`AGENT_DEVICE_DAEMON_BASE_URL`), an attached session, and a provider without `Storage` fail with `UNSUPPORTED_CAPABILITY`. A snapshot is a gzip of a tar capped at 128 MiB (64 MiB compressed). What an attempt saved or restored is wiped when the attempt ends; a worker writes a receipt of the apps to wipe in the OS temporary directory, and a replacement worker clears them before it reuses the device (`ENGINE_FAILURE` when it cannot, or when the receipt is unreadable or an operation is still pending). A provider's `SetAsync` calls `DeviceStorageContext.OnMutate` before its first write.
- A mobile target's context carries the device's own calls flat on it: they are `context.Members<Device>()`, with `context.Metadata` a `MobileMetadata(DeviceId, DeviceName, Session)`; a test class derived from `MobileAppTest` sees the same members on `MobileContext`. The app's builds are `App.Members<MobileApp>()`, the screen's viewport and selector are `Screen.Members<MobileScreenMembers>()`, the screen's keyboard is `Screen.Keyboard`, and the app's lifecycle is `App.OpenAsync()` and `App.CloseAsync()`. Each call is a step under its API name (`context.setLocale`, `app.close`, `screen.viewport`, `app.install`); `Locator` records none. Device methods other than `ForegroundAppAsync()` can run before `App.OpenAsync()` without launching an app; screen reads still require `App.OpenAsync()` or `Screen.NavigateAsync()`. After `App.CloseAsync()`, methods that need an active session fail with `APP_NOT_OPEN` until an app opens again.
- `MobileContext` (`MobileAppTest.MobileContext`) holds the device controls of the test's session: `HomeAsync`, `ForegroundAppAsync`, appearance, locale, and the other controls. `Screen.Members<MobileScreenMembers>().ViewportAsync()` reads `ViewportSize(Width, Height)` in the coordinate space of `Screen.TapAtAsync`. Each call takes a fresh snapshot, but a snapshot without bounds returns the size the session already learned, or the logical size a screenshot reports; `ENGINE_FAILURE` only when no size can be determined. `Screen.Members<MobileScreenMembers>().Locator(selector)` is a `Locator` from an agent-device selector (`"id=SW_VERSION_SPECIFIER"`, `"role=text label=\"26.2\""`), for nodes the `Screen` queries cannot name. It polls and is strict like any locator, and it needs the test's session (a test class derived from `MobileAppTest` has one). A selector agent-device cannot parse fails when the locator resolves, as `ENGINE_FAILURE`.
- A launch on a mobile target selects one local device for that client with `ContextOptions.Overrides = new MobileLaunchOptions { Device = "iPhone 17 Pro" }` (or `LaunchOptions.Overrides` in a program), by name, simulator UDID, or Android serial; it takes precedence over `E2E_DEVICE` for that client. The override is checked at validate, prepare, and open: a launch naming another device than an attached session fails with `INVALID_CONFIG` (`the launch names device ...`), and a launch naming the attached device with different case still drives the primary surface without a boot.
- `AttachesToRunningApp` is true with `E2E_MOBILE_PROVIDER=devflow`. Use it in `Assume.That` for a test that needs a relaunch.
- The environment wins over the config: `E2E_MOBILE_PLATFORM` (`ios` or `android`), `E2E_MOBILE_APP_PATH`, `E2E_MOBILE_DEVICE`, `E2E_MOBILE_PROVIDER` (`local`, `limrun`, or `devflow`), `E2E_DEVFLOW_PORT`, and `E2E_DEVFLOW_APP`.
- The base class adds no `[Category]`. Tag your tests, for example `[assembly: Category("Device")]`, so a run without a device can skip them.

## Test ids by framework

`GetByTestId` reads the accessibility identifier on iOS and the resource id on Android. Each UI framework sets them its own way:

| Framework | Set the id with |
| --- | --- |
| React Native | `testID` |
| SwiftUI | `.accessibilityIdentifier()` |
| UIKit | `view.accessibilityIdentifier`, or Identifier in Interface Builder's Identity inspector |
| Jetpack Compose | `Modifier.testTag()` |
| Compose Multiplatform | `Modifier.testTag()` |
| Flutter | `Semantics(identifier:)` |
| .NET MAUI | `AutomationId` |
| NativeScript | `testID` (see NativeScript test ids below) |

- On Android, a native `android:id` and a .NET MAUI `AutomationId` read as `<package>:id/<id>`. `GetByTestId("greet")` finds them without the app's package, as on iOS, when nothing matches the full id. Framework ids such as `android:id/content` match only in full.
- On Android, Compose hides test tags until a root composable sets `Modifier.semantics { testTagsAsResourceId = true }`. Without it, `GetByTestId` finds nothing. iOS reads a Compose Multiplatform tag as is, so a shared screen sets the flag in its Android activity.
- In SwiftUI, an `.accessibilityIdentifier()` on a container such as a `VStack` replaces the ids of every element inside it. `GetByTestId` then fails with `LOCATOR_AMBIGUOUS` on the container's id and finds nothing for the children's ids. Put `.accessibilityElement(children: .contain)` before the identifier to keep both.
- In Flutter, wrap a button's `Semantics` in `MergeSemantics` so the id and the button role land on one node.

### NativeScript test ids

In a NativeScript app, `testID` and `accessibilityIdentifier` set the same id: `GetByTestId("login-button")` finds `<Button text="Login" testID="login-button" />` on both platforms. `accessibilityLabel` sets the name, not the id. On Android, NativeScript puts it before the text, so `<Button text="Help" accessibilityLabel="Open help" />` is named `Open help. Help`. Match it with `GetByRole("button", new Regex("^Open help"))`.

## A test

`Screen` finds controls by test id (the MAUI `AutomationId`). The agent works out which field and button to use. Pair each agent step with a check that does not call the model. This is an excerpt of `GreetingTests.cs`.

```csharp
    [Test]
    public async Task The_agent_gets_a_greeting()
    {
        // The agent works out which field and button to use.
        await Agent.ActAsync(
            "get the app to greet {name}",
            new ActOptions { Params = new Dictionary<string, object?> { ["name"] = "Grace" } }
        );

        // Each agent step is paired with a check that does not call the model.
        await Expect.That(Screen.GetByTestId("greeting")).ToHaveTextAsync("Hello, Grace!");
    }
```

## Roles

`Screen.GetByRole` on a device matches the role each element type maps to. A type not listed keeps its own simple name, lower-cased, with a hyphen put between a lower-case letter or digit and the capital that follows it, and whitespace and `_` turned into hyphens (`PickerWheel` is `picker-wheel`). Nothing else is split or removed: `$` stays, and a run of capitals is not broken up, so `Widget$IconView` is `widget$icon-view` and `GLSurfaceView` is `glsurface-view`. It matches only when you pass that name. `GetByRole` takes the role as a string, so any such name works. A node the platform reports editable is a `textbox`, unless it already maps to `combobox` or `searchbox` (`GetByRole("textbox")` does not find an editable node whose role is `searchbox`).

| Role | iOS | Android |
| --- | --- | --- |
| `button` | `Button`, `PopUpButton` (a SwiftUI `Menu`) | `Button`, `ImageButton`, `MaterialButton` |
| `link` | `Link` | React Native's `role="link"`, see below |
| `textbox` | `TextField`, `SearchField`, `TextView`, `EditText`, `SecureTextField` | `EditText`, `AutoCompleteTextView`, `TextInputEditText`, `SearchView` |
| `combobox` | | `Spinner` |
| `switch` | `Switch`, `Toggle` | `Switch`, `SwitchCompat`, `SwitchMaterial`, `ToggleButton` |
| `checkbox` | `CheckBox` | `CheckBox`, `MaterialCheckBox` |
| `radio` | `RadioButton` | `RadioButton` |
| `radiogroup` | `RadioGroup` | `RadioGroup` |
| `slider` | `Slider` | `SeekBar`, `Slider` |
| `spinbutton` | `Stepper` | `NumberPicker` |
| `progressbar` | `ProgressIndicator` | `ProgressBar` |
| `status` | `ActivityIndicator` | |
| `image` | `Image`, `ImageView` | `ImageView` |
| `heading` | `Heading`, `Header` | A view flagged as a heading |
| `list` | | `RecyclerView`, `ListView`, `AbsListView` (React Native's `FlatList`), `GridView` |
| `listitem` | `Cell`, `ListItem`, `TableCell`, `CollectionCell` | |
| `row` | `TableRow` | |
| `tablist` | `TabBar`, `TabGroup`, `SegmentedControl` | `TabLayout`, `TabWidget`, `BottomNavigationView` |
| `tab` | `Tab`, `TabBarItem`, `TabBarButton`, and a `Button` inside a `TabBar` or `SegmentedControl`, through any `Other` wrappers between them | `TabLayout$TabView`, `BottomNavigationItemView` |
| `menu` | `Menu` | |
| `menubar` | `MenuBar` | |
| `menuitem` | `MenuItem`, `MenuBarItem`, `MenuButton` | |
| `toolbar` | `Toolbar` | `Toolbar` |
| `alert` | `Alert` | |
| `dialog` | `Dialog`, `Sheet`, `ActionSheet` | |
| `navigation` | `NavigationBar` | |
| `group` | | `ScrollView`, `ViewGroup`, `View`, `ComposeView`, `ViewFactoryHolder`, `CardView`, and any other `*Layout` |

A tap on a SwiftUI `Menu` presses the unnamed button inside it, which has the role `group`. On iOS 26, agent-device refuses that press for some menus, and the tap fails with `ACTION_FAILED`.

React Native writes a role the platform has no type for into the accessibility value on iOS (`checkbox, unchecked`) and into the role description on Android (`Tab List`). A node with one of these descriptions takes the role in place of its type's. The description and the role it gives: `alert` is `alert`, `checkbox` is `checkbox`, `combo box` is `combobox`, `menu` is `menu`, `menu bar` is `menubar`, `menu item` is `menuitem`, `progress bar` is `progressbar`, `radio button` is `radio`, `radio group` is `radiogroup`, `scroll bar` is `scrollbar`, `spin button` is `spinbutton`, `switch` is `switch`, `tab` is `tab`, `tab list` is `tablist`, `timer` is `timer`, and `tool bar` is `toolbar`. Match the role, not the description: `GetByRole("radio")` finds a `radio button`. On Android a node flagged as a heading is a `heading` even when its description says `checkbox`; on iOS the description in the value wins over the type. On iOS only an `Other` carries one, and the state words after the role set `checked` and `expanded` (`checked`, `unchecked`, `expanded`, `collapsed`). `mixed` and `busy` set no state and stay in the value, so `checkbox, busy, checked, ready` has the value `busy, ready`; the rest after the state words is the node's value.

On Android, React Native's `role="link"`, which expo-router's `Link` sets, is a `link`, and a `Text` link matches once. Before React Native 0.84, Android names a `Text` link by its text, even when an `accessibilityLabel` gives it a different name on iOS.

React Native writes the Android description in the device's language, so on a device whose word for it isn't one of these, such as French `Lien` for `Link`, the node keeps its type's role.

`StaticText` and `Text` on iOS and `TextView` on Android are `text`, and an Android `WebView` is `document`. Find text with `GetByText`.

On a device or a desktop app, `GetByText` matches the text a node shows, not its accessible name. A text that an app gives another accessible name (`5` named `Words`, or an Android text with a content description) answers `GetByText("5")` and `GetByLabel("Words")`, never `GetByText("Words")`. Only a node that shows no text, such as an icon button, matches by its accessible name. In a browser `GetByText` reads text content only. `Filter(hasText: ...)` still reads names, text, and values, so it keeps a node `GetByText` does not find by that string. This is a breaking change: replace `GetByText(name)` with `GetByLabel(name)`, or query the text the node shows.

What a text field shows depends on the platform:

| Platform | `GetByText` finds a field by |
| --- | --- |
| Android | What it holds, or its hint while it is empty. Its content description answers `GetByLabel`. |
| iOS | Its label, the one string iOS reports for it. |
| macOS | Its accessible name: a field has no text of its own. |

## Visibility

A device node is hidden when the platform reports it off screen. The soft keyboard also hides a control when it covers the entire on-screen part of the control on iOS, or its centre on Android. `ToBeVisibleAsync`, `ScrollUntilVisibleAsync`, and `GetByRole` treat a hidden field like a field scrolled out of view. The keyboard's own keys, suggestion bar, and dock stay visible, and so does the focused field.

- The keyboard's area is the frame agent-device measures. When a capture has no frame, the area runs from the top of the keyboard in the tree to the bottom of the screen. A full-width keyboard also covers the dock under it.
- A container whose centre is under the keyboard stays visible while one of its children shows above it.
- On iOS, if the keyboard covers the centre of a control, use `TapAsync(new TapOptions { Position = ... })` to tap an exposed part of it.
- A node under another view, such as a footer the keyboard lifts, is not hidden. When agent-device finds the cover, locator actions such as `TapAsync()` and `FillAsync()` wait and run once the cover is gone (as when a drawer closes), up to `actionTimeout` or the call's `timeout`. If the cover is still there when the time runs out, the action fails with `ACTION_FAILED`, and the message names the cover. A tap or fill under the keyboard waits the same way. For a cover that stays, dismiss it, or scroll the target clear of it.
- On iOS, the keyboard includes the Globe and Dictate buttons. `FillAsync()` and `ClearAsync()` also check the field's centre, because iOS can tap there to focus it. To tap a keyboard key, locate the key itself.
- If an incomplete iOS screen capture leaves keyboard visibility unknown, `LongPressAsync()`, `FillAsync()`, and `ClearAsync()` can fail even when a normal tap works. Dismiss the keyboard or wait for a complete capture before retrying.

On iOS, `Screen.TapAtAsync()`, `Screen.DoubleTapAtAsync()`, and a tap with `TapOptions.Position` fail with `ACTION_FAILED` if the keyboard covers the point, or iOS can't tell whether it's clear. When iOS confirms the keyboard is absent, you can tap by coordinates even on a screen with no accessible controls.

While the keyboard moves, `BoundingBoxAsync()` returns `null`. Wait for it to settle or call `await Screen.Keyboard.DismissAsync()`, then read the point again before retrying. The control may have moved.

## Coordinates

On Android, element boxes (`BoundingBoxAsync`), `Screen.Members<MobileScreenMembers>().ViewportAsync()`, `Screenshot` clips, the points of `Screen.TapAtAsync` and `Screen.SwipeAsync`, `MobileContext.UnstableRaw`, and `MobileTools.UnstableDeviceSession` use density-independent pixels (dp), like points on iOS. `MobileOptions.Coordinates` (`MobileCoordinates.Dp`, the default, or `MobileCoordinates.Px`) sets the unit; it is Android only, and an iOS target that sets it is `INVALID_CONFIG`.

- `Dp` needs an agent-device daemon of 0.21.47 or newer; an older one fails at startup with `UNSUPPORTED_CAPABILITY` naming the upgrade and `Coordinates = MobileCoordinates.Px`. The port's pinned daemon (`AgentDeviceVersion.Pinned`, 0.22.9) converts, so dp is the default on every Android target.
- `Px` keeps the same surfaces in physical pixels: Revyl Android, older daemons, or a suite written in physical pixels.
- Under `Dp`, a device that reports no display density fails every screen read, locate, screenshot, and point action with `UNSUPPORTED_CAPABILITY` naming `Coordinates = MobileCoordinates.Px`.
- `Screen.Members<MobileScreenMembers>().ViewportAsync()` is exact points on iOS and whole dp on Android. An Android box is whole physical pixels over the density, so it can differ from the layout's dp value by a fraction (100.19 for 100 dp at density 2.625): compare with a tolerance.
- A `DeviceLease.Client` may not set `coordinateUnit` or `coordinateDensity`.
- Adopting `Dp` on a suite: divide hard-coded Android points and `Clip` rectangles by the density (2.625 at 420 dpi), regenerate Android `ToHaveScreenshot` baselines (`Scale = ScreenshotScale.Device` keeps native size), and re-record Android agent steps that tap or swipe at a point.

## Device controls

`App.OpenAsync` launches or foregrounds an app. `new MobileAppOpenOptions { Restart = true }` starts it fresh. On Android, an `App.OpenAsync()` for an app that sits behind its crash dialog restarts the app as `Restart = true` does, with the target's launch arguments and permissions. An app that crashes again as it starts fails the call. This is an excerpt of `DeviceTests.cs`.

```csharp
    [Test]
    public async Task Keeps_the_count_after_the_app_goes_to_the_background()
    {
        // ...
        await Screen.GetByTestId("increment").TapAsync();
        await Expect.That(Screen.GetByTestId("counter")).ToHaveTextAsync("Count: 1");

        await MobileContext.HomeAsync();
        await App.OpenAsync();

        await Expect.That(Screen.GetByTestId("counter")).ToHaveTextAsync("Count: 1");
        Assert.That((await MobileContext.ForegroundAppAsync()).BundleId, Is.EqualTo(AppId));
    }
```

The fixture also has `SetAppearanceAsync(Appearance.Dark)`, `SetLocaleAsync("fr-FR")` (see "Run the app in another language"); app builds are `App.Members<MobileApp>().InstallAsync()`.

`MobileContext.SetLocationAsync` refuses a latitude outside -90 to 90, a longitude outside -180 to 180, or a coordinate that is not a finite number with `INVALID_ARGUMENT`, before any device command.

`App.Members<MobileApp>().UninstallAsync(app)` removes an app by bundle id or package and `App.Members<MobileApp>().IsInstalledAsync(app)` checks for one; without an id, both use the pinned app (none pinned is `APP_NOT_OPEN`, the engine's `INVALID_STATE`). Both resolve to a `bool`: `UninstallAsync` to whether the app was installed, so removing an id that is not there passes. `IsInstalledAsync` also matches the app's display name as the device lists it and counts system apps (Android: launchable apps only). Removing the app on screen leaves the device on its home screen and drops locators resolved before. Removing the build `InstallAsync` pinned, on a target with no `BundleId`, unpins it, so `App.OpenAsync()` needs another install. The device keeps the removal for later tests: reinstall in a `finally`. Neither works on TestMu.

`App.Members<MobileApp>().InstallAsync(options: new InstallAppOptions { Reinstall = true })` removes the app and installs the build with no data (it needs an app: `InstallAppOptions.App`, the engine's build, or the pinned app; and it is refused on TestMu), for upgrades and fresh installs. To repeat onboarding with the same Android build, set `app.bundleId` to the installed package: `Context.Storage.ClearAsync()` resets the app's data and permissions and leaves the app installed and closed, and the next `App.OpenAsync()` launches it fresh and applies the configured permissions again.

`MobileContext.UnstableRaw` gives the session name, device id and name, a `Selection` (`ToArgs()` it into a call), and an agent-device `IDeviceClient` (`Client`) bound to the test's session, for what `MobileContext` does not cover (`raw.Client.CallAsync("apps.list", raw.Selection.ToArgs(), ct)`). Client calls are not steps: no report, trace, replay, or secret redaction. On the agent-device client (TestMu refuses every setting and some calls with `UNSUPPORTED_OPERATION`), it takes the `DeviceMethods` calls, among them `command.hardwareButton` (`button`: `power`, `volume-up`, `volume-down`), and `settings.update` with the settings `permission`, `clear-app-state`, `reset-keychain`, `location`, `wifi`, `airplane`, `appearance`, `text-size`, `animations` (Android only), `faceid`, `touchid`, `fingerprint`; anything else throws `NotSupportedException`. A custom agent tool gets the running attempt's `RawDeviceSession` from `MobileTools.UnstableDeviceSession(engines)` (pass every device engine; `INVALID_STATE` outside an attempt with no open surface or with several open, or inside an attempt with no open surface; when several are open, a call made inside an attempt picks that attempt's own surface, or the surface of the attempt's serial group when the calling attempt is a member; declare a tool whose client calls change the device `mutates: true`, since a cache replay stops at it and hands off). Unstable: may change or go away in any release. After the worker disposes the session, reading it throws `INVALID_STATE`.

`Screen.Keyboard.DismissAsync()` presses the keyboard's own dismiss key where it has one (Android, iPad). An iPhone keyboard has none, so it drags a short way, horizontal first and vertical second, then on iOS pans down across the keyboard for an interactive dismissal (the only gesture that can start on a list row, and one that skips fields in a dense SwiftUI form), and stops as soon as the keyboard is gone. Each drag starts at the point nearest the centre of the screen that no control in the captured accessibility tree covers, inside a scroll view when the screen has one, to avoid pressing a button or toggling a checkbox. A control the tree leaves out, such as pressable text, can still be hit. The simulator's "Speed up your typing" tip goes through its Continue button first. With several Continue buttons under the tip, close it manually. A screen with no clear point above the keyboard, a keyboard whose top is unknown, one iOS can't place on the screen, or one that outlives the drags, fails with `UNSUPPORTED_CAPABILITY`. The message names the alternatives: the app's own Done or close control, or pressing Enter on the field. A keyboard still moving, or an incomplete capture that leaves its visibility unknown, fails with `ENGINE_FAILURE`; a drag may already have moved the screen, so check the target again before tapping. A replayed step whose dismissal may have moved the screen hands over as uncertain, and a step with such a failure is not recorded.

`Screen.Keyboard.TypeAsync(text)` and `Screen.Keyboard.PressAsync(key)` (`Enter`, `Space`, `Backspace`, or one character) send input to whatever field holds focus, with no locator; prefer `FillAsync` and `PressAsync` on the field's locator when the tree lists it. Both change the screen, so they count as actions for the transition budget like `Screen.Keyboard.DismissAsync()`. Revyl iOS fails both (it enters text only at a point).

`MobileContext.PressButtonAsync(HardwareButton.VolumeUp | VolumeDown | Power)` presses a hardware button as a step that counts as an action for the transition budget: all three on an Android phone or emulator, the volume buttons on a physical iPhone or iPad, `UNSUPPORTED_CAPABILITY` on an iOS simulator and an Android TV, `INVALID_ARGUMENT` for a value outside the enum. It completes once the press is sent, so assert on the screen next (Android shows its volume panel). It is not an agent tool.

`MobileContext.PressRemoteAsync(RemoteKey)` presses one TV remote button as a step that counts as an action for the transition budget: `Up`, `Down`, `Left`, `Right`, `Select`, `Back`, `Menu`, `Home`, `Play`, `Pause`, `PlayPause`, `Stop`, `Rewind`, `FastForward`, `Next`, `Previous`. An Android TV takes all of them; an Apple TV takes the D-pad, `Select`, `Back` (the same Siri Remote button as `Menu`), `Menu`, and `Home`. Any other device or button is `UNSUPPORTED_CAPABILITY`, a value outside the enum `INVALID_ARGUMENT`. `MobileTools.TvTools(engines)` is the agent's `tv_remote` tool (`key`, and up to 20 `times`), a pack of its own beside `MobileTools.Create`.

`MobileContext.FoldAsync(FoldPose)` puts an iPhone Duo simulator or a foldable Android emulator in the `Closed`, `HalfOpen`, or `Open` pose; any other device is `UNSUPPORTED_CAPABILITY`. The pose is never reset, so fold back in the test's teardown. `MobileTools.FoldTools(engines)` is the agent's `fold` tool (`pose`: `closed`, `half-open`, or `open`), a pack of its own beside `MobileTools.Create`; put it on a named agent when a device without a hinge shares the foldable's platform.

`MobileContext.ShakeAsync()` shakes an iOS simulator or an Android emulator once and completes when the shake is sent, so assert on what the app shows next (a React Native dev build opens its dev menu). A physical device, a TV or watch target, and a device a provider drives through its own backend (WebDriver, a provider's own iOS simulator) are `UNSUPPORTED_CAPABILITY`; an emulator console that refuses the shake is `ENGINE_FAILURE`. It counts as an action for the transition budget. It is not an agent tool.

`MobileContext.LockAsync()` locks the screen and `MobileContext.UnlockAsync()` unlocks it, each completing once the device reports the new state (Android 11 or newer, or an iOS simulator). Both are steps that count as actions for the transition budget. `UnlockAsync` never enters a PIN, pattern, password, or passcode, and a lock that asks for one is `UNSUPPORTED_CAPABILITY`, as is a physical iPhone or iPad, a TV, a backend with no lock command, and (on Android 16 or newer) a screen lock set to None for `LockAsync`. A lock left behind by a failed test stays for the next one: call `UnlockAsync` in `finally`, before `App.CloseAsync()`, since both need the app session. For Appium's `lock(seconds)`, wait between the two calls.

`MobileContext.IsLockedAsync()` reads whether the screen is currently locked, without changing anything on it: Android's keyguard state on a phone or tablet, SpringBoard's lock state on an iOS simulator (the same state `LockAsync` and `UnlockAsync` wait for). It returns `false` when no lock screen is up, including an Android device whose screen lock is set to None or an iOS simulator whose display turned off without locking. It changes nothing on the device and does not count as an action for the transition budget. A device agent-device cannot lock (a physical iPhone or iPad, an Android TV or Apple TV, or a device a provider drives through a backend with no lock-screen status support), or a daemon older than agent-device 0.21.47, is `UNSUPPORTED_CAPABILITY`; a device that cannot report its lock state, or reports an unexpected state, is `ENGINE_FAILURE`. It runs on the app session: after `App.CloseAsync()` it fails with `APP_NOT_OPEN` until `App.OpenAsync()` opens an app.

`((MobileKeyboard)Screen.Keyboard).IsShownAsync()` returns whether the soft keyboard is on screen, from a capture taken again (within the action timeout) while the keyboard is still moving. It answers from what agent-device reported for it (a visibility probe, a measured or derived frame, or proof that there is none), else from the keyboard or a key drawn on screen in the accessibility tree; the suggestion strip alone, as with a hardware keyboard, is not one. Only agent-device's proof answers `false`. It throws when the capture cannot answer: `ENGINE_FAILURE` while the keyboard is moving or the tree is sparse or cut, `UNSUPPORTED_CAPABILITY` when agent-device did not prove the keyboard absent and the tree lists none (the message names the reason). It reads the screen as it is now, so right after an action that opens or closes the keyboard, poll it: `await Expect.Poll(() => ((MobileKeyboard)Screen.Keyboard).IsShownAsync()).ToBeAsync(false)`. A poll reads again after any error, so an `UNSUPPORTED_CAPABILITY` that lasts (a provider that cannot read the keyboard) waits out the whole poll timeout. It changes nothing on the device.

To seed the photo library for a picker test, add the photo from the host before `App.OpenAsync()`. On an iOS simulator run `xcrun simctl addmedia <Device.UnstableRaw.DeviceId> <file>` (start the process with `ProcessStartInfo.ArgumentList`). `addmedia` adds a copy on every call, and an agent step cannot tell identical photos apart, so leave a marker file under the simulator's `dataPath` (`xcrun simctl list devices -j`) and add the photo once. The system picker's photos are in the screen tree, each an `image` named `Photo, ` and the date taken; the picker sorts newest first by the EXIF date. The recipe is unchecked on Android. See the "Photos for a picker test" section of the mobile guide in `docs-site` for the full sample.

## Choosing a device

**A local simulator or emulator.** Without `MobileOptions.Device`, the engine drives every booted device of the platform that no other agent-device session holds, as many as the run has slots. A device another tool holds through its own agent-device session is skipped. Without `Device`, a local run logs each selected device with its id when that differs from its name, and lists any other free booted devices when more are booted than this run's slots (`min(workers, runnable work units)`). In CI (`CI=true`), when more free booted devices match than this run needs (fewer runnable work units, such as a single-unit run, a small shard, a `--last-failed` retry, or a standalone launch, reduce the slots below `workers`) and neither `Device` nor `--device` (`E2E_DEVICE`) is set, `prepare` fails with `INVALID_CONFIG` and lists the matching devices. A device another session claims while `prepare` runs is swapped for the next free one; with none free, a run with several workers goes on with one fewer, and a device a short-lived command refused after the boot stays with its slot. A named device or a leased device is never swapped. With every booted one held, `prepare` fails with `ENGINE_FAILURE` naming the holding sessions: boot another device, close a holding session, or name the device. A booted device nothing holds, such as one you use by hand, stays in the pool: name the device to keep the run off it. Name a connected phone in `MobileOptions.Device` (or an entry of `MobileOptions.Devices`) by its name or by the id `agent-device devices --platform <platform>` lists: the hardware UDID on iOS (not the Identifier column of `xcrun devicectl list devices`), the adb serial on Android. Use the id to tell two phones of the same model apart. `prepare` and `e2e doctor` read that list once and select an entry equal to a booted device's id (case aside) as that id; a failed listing fails `prepare`, and leaves `e2e doctor` the name. A simulator UDID or an emulator serial needs no listing, and a shut-down AVD stays a name. A paired iPhone or iPad that is reachable (USB or network) counts as booted and joins the pool. With none booted and none named, agent-device boots a shut-down one: on iOS an iPhone over an iPad over an Apple TV, on Android a phone or tablet over a TV, then the newest OS, then name order (a stopped Android emulator reports no OS version, so the name decides). Each device's `prepare` logs one line of how long its steps took, a failed step included: `<device>: boot 36.3s, iOS runner 61.6s` (`iOS runner` on iOS only). `prepare` does not open the app: the first `App.OpenAsync()` launches it once, with the target's launch arguments and permissions. Before that first open, a screen read fails with `APP_NOT_OPEN` on iOS and reads whatever is on screen on Android, so start each test with `App.OpenAsync()`; on a reused device, automatic video can show the previous foreground app until then. A runner start that fails is logged and left to the first attempt (a cancellation or an iOS runner failure that is busy or wedged ends the run). Set `E2E_MOBILE_PLATFORM=android` for an emulator. `MobileOptions.Devices` is a device pool: for a standalone engine one worker per entry; in `MobileAppTest`, parallel fixtures lease their devices from it, so two test files run at once on two simulators without separate CI jobs, and a test waits while every device is in use. The port has no `workers` key in `e2e.config.json`: the test framework owns parallelism. Boot exactly one device:

```bash
xcrun simctl boot "iPhone 17"
dotnet test samples/MobileApp.E2ETests
```

To pick a device, set `E2E_MOBILE_DEVICE` (the sample reads it into `MobileOptions.Device`) to a UDID. List UDIDs with `xcrun simctl list devices available`. A name works only when one simulator has it. Many machines have two simulators with one name, one per runtime. When no device is booted and the choice is ambiguous, the run fails with `AgentDeviceError` code `AMBIGUOUS_MATCH` and a message such as `10 devices match this request equally; select one explicitly.` The details list the devices. Boot one, or set the UDID.

**A device an agent-device session already holds.** A run never takes a device another agent-device session holds, and every held-device error says so: `prepare` fails with `ENGINE_FAILURE` and, when a session you opened holds it, ends with ``run inside a holding session with `AGENT_DEVICE_SESSION=<name>` ``. Set `AGENT_DEVICE_SESSION` (agent-device's own variable; find the name with `npx agent-device session list`) to run inside that open session instead: `AGENT_DEVICE_SESSION=qa dotnet test`. A local target also attaches when `MobileOptions.Session` is the exact name or address of a session open on its platform, and stays the prefix of the sessions the run opens for itself otherwise (and when no daemon runs). `AGENT_DEVICE_SESSION` wins; a blank one is ignored; a target whose devices a provider leases never attaches. The target runs on one worker on the session's device, in place of `Device` (with `E2E_DEVICE` or a launch's `MobileLaunchOptions.Device` set, it must name that device), starts no daemon, boots nothing, and leaves the session open when the run ends. `App.CloseAsync()` fails with `UNSUPPORTED_CAPABILITY` there, since closing the app would end the session; use `App.OpenAsync(new MobileAppOpenOptions { Restart = true })`. A recording the session's owner already runs is never stopped: starting video fails instead. A second context opened beside it takes another free device under a session of its own. `ENGINE_FAILURE`: the session is not open, no daemon answers, or the name matches several sessions (pass one by its address). `INVALID_CONFIG`: the session is on the other platform, is one an e2e run opened for itself, or `E2E_DEVICE` or a launch's `MobileLaunchOptions.Device` names another device. `UNSUPPORTED_CAPABILITY`: another target of the run already drives the device, or another target or session in this process already attached to the session (across processes nothing stops a second). The target reaches the daemon agent-device's own CLI uses — one already running in `AGENT_DEVICE_STATE_DIR` (`~/.agent-device` when unset) over its socket or HTTP transport, or a remote daemon at `AGENT_DEVICE_DAEMON_BASE_URL` — lists it without starting one, and `e2e doctor` reports the session as an `attach-session` check.

**A hosted Limrun simulator.** Add the `E2E.Limrun` package and set `MobileOptions.Provider`:

```csharp
using E2E.Limrun;

var provider = new LimrunSimulators(new LimrunSimulatorsOptions { HardTimeout = "15m" });
```

The provider leases one Limrun iOS simulator or Android emulator when the engine prepares, installs `App.AppPath` before the tests start, and deletes the device when the run ends. Set `LIMRUN_API_KEY` in the environment that starts the tests. `LIMRUN_BASE_URL` reaches another API. `LimrunSimulatorsOptions` sets `Region`, `HardTimeout` (default `1h`, a Go duration such as `30m`), `Ios.Model`, `Android.Model`, and `Android.OsVersion` (default `15`). Set a short `HardTimeout`, so an interrupted run does not stay billed. The sample turns this on with `E2E_MOBILE_PROVIDER=limrun`:

```bash
export LIMRUN_API_KEY=...
E2E_MOBILE_PROVIDER=limrun dotnet test samples/MobileApp.E2ETests
```

The NUnit and xUnit run fixtures and `Runner.RunAsync` run the engine's prepare hook once per engine, before its first test, and its finish hook when the run ends, so every test shares the one leased device and the run releases it. Without a run fixture, the process exit releases it.

**A hosted BrowserStack device.** Add the `E2E.BrowserStack` package and set `MobileOptions.Provider`:

```csharp
using E2E.BrowserStack;

var provider = new BrowserStackDevices(new BrowserStackDevicesOptions
{
    Device = "Google Pixel 7",
    OsVersion = "13.0",
    App = "https://example.com/app.apk", // a bs:// id, an https URL, or a local path
    AppiumVersion = "3.2.0",
});
```

The provider leases one BrowserStack App Automate real device for each worker slot, installs `App` (so leave `MobileAppDeclaration.AppPath` out), and ends the session when the run ends, through the daemon before stopping it. A release fails the run when agent-device cannot confirm it ended the session: when BrowserStack session cleanup fails (with more than 20 seconds of `CleanupTimeout` remaining) or goes unconfirmed across daemon stop, or when the daemon exits during the run. On Windows, ending the session before daemon stop also needs more than 20 seconds of remaining `CleanupTimeout` (keep the default 30 seconds). Set `BROWSERSTACK_USERNAME` and `BROWSERSTACK_ACCESS_KEY` in the environment that starts the tests (`BROWSERSTACK_API_ENDPOINT` reaches another API). `Device` and `OsVersion` must match the App Automate catalog exactly. Set `AppiumVersion`, or BrowserStack runs Appium 1.x. Options: `Project`, `Build`, `SessionName`, `Orientation`, `GeoLocation`, `Timezone`, `Language`, `Locale`, `NetworkProfile` or `CustomNetwork`, and `NoResignApp` (iOS only). `E2E_MOBILE_PROVIDER` and `e2e explore`/`e2e mcp` do not know it: set the provider in code. Not verified against a live account.

**A hosted Argent Cloud iOS simulator.** Add the `E2E.Argent.Mobile` package and set `MobileOptions.Provider`:

```csharp
using E2E.Argent.Mobile;

var provider = new ArgentDevices(new ArgentDevicesOptions
{
    Device = "iPhone 17 Pro", // optional: else a booted iPhone, else the first iPhone on the newest iOS
    ReversePorts = [8081],    // optional: local ports the simulator reaches
});
```

The provider leases one Argent Cloud machine and iOS simulator for each worker slot through the `argent-cloud` client (installed from npm into the cache on first use, so the runner needs Node 22.12 or newer and network access to npm and github.com; Apple silicon macOS or Linux only, no Xcode), installs the build from `MobileAppDeclaration.AppPath` itself, and logs out of the machine when the run ends (a watchdog does it if the test host dies). Set `ARGENT_CLOUD_API_KEY` in the environment that starts the tests (`ARGENT_CLOUD_BIN` or `ArgentDevicesOptions.ArgentCloud` runs another client). Options: `Device`, `AcquireTimeout` (seconds, default 600), `ReversePorts`, `ArgentCloud`. `E2E_MOBILE_PROVIDER` and `e2e explore`/`e2e mcp` do not know it: set the provider in code. Not verified against a live account.

**A hosted TestMu AI device.** Add the `E2E.TestMu.Mobile` package and set `MobileOptions.Provider`:

```csharp
using E2E.TestMu.Mobile;

var provider = new TestMuDevices(new TestMuDevicesOptions
{
    Device = "Galaxy S22 Ultra 5G",
    OsVersion = "14",
    App = "https://example.com/app.apk", // an lt:// id, an https URL, or a local path
    DeviceType = TestMuDeviceType.Virtual, // or Real
});
```

The provider leases one TestMu AI emulator, simulator, or real device for each worker slot, through agent-device's `@agent-device/testmu` plugin (installed from the npm registry for each lease, so the runner needs Node and network access to it), installs `App` (so leave `MobileAppDeclaration.AppPath` out), and ends the session when the run ends, through the daemon before stopping it. A release fails the run when agent-device cannot confirm it ended the session. Set `LT_USERNAME` and `LT_ACCESS_KEY` (or `TESTMU_USERNAME` and `TESTMU_ACCESS_KEY`) in the environment that starts the tests (`TESTMU_API_ENDPOINT` reaches another sessions API). `Device` and `OsVersion` must match the catalog exactly: `18.0` on a virtual iOS device, `18` on a real one, `14` on Android. Options: `Project` (default `e2e`), `Build` (the run id), `SessionName` (`e2e-<run id>-<target>-<slot>`, with `-<slot>` added when the target leases more than one device), `Orientation`, `GeoLocation`, `Timezone`, `Language`, `Locale`, `AppiumVersion`. An attempt that records video links TestMu AI's recording of the whole session, found by `Build` and `SessionName`. `E2E_MOBILE_PROVIDER` and `e2e explore`/`e2e mcp` do not know it: set the provider in code. Not verified against a live account.

**A hosted Revyl device.** Add the `E2E.Revyl.Mobile` package and set `MobileOptions.Provider`:

```csharp
using E2E.Revyl.Mobile;

var provider = new RevylDevices(new RevylDevicesOptions
{
    App = "https://builds.example.com/app.apk", // an https URL; leave it out to install the target's App.AppPath
    Device = "Pixel 7",
    OsVersion = "Android 14", // optional: Revyl's default for the model
});
```

The provider leases one Revyl iOS simulator or Android emulator for each worker slot, through agent-device's `@agent-device/revyl` plugin (installed from the npm registry for each lease, so the runner needs network access to it). Revyl installs `App` when it starts the device, so leave `MobileAppDeclaration.AppPath` out; without `App`, the device starts with no app and the lease installs the target's `MobileAppDeclaration.AppPath` on it. `App` must be an `https` URL without credentials, and `Device` is a model from Revyl's catalog (`iPhone 17 Pro Max`, `Pixel 7`). Set `REVYL_API_KEY` in the environment that starts the tests (`REVYL_API_URL` reaches another backend). A screen read takes about 2.5 s, so raise the assertion timeout to 15 seconds. Revyl devices do not record video, and text is entered at a point: use `Fill`, not `PressSequentially`. `SetNetwork`, `SetAirplaneMode`, `ClearLocation`, `SetBiometrics`, `EnrollBiometrics`, `Clipboard`, and `SetClipboard` fail with `UNSUPPORTED_CAPABILITY`. A release fails the run when agent-device cannot confirm it ended the session. `E2E_MOBILE_PROVIDER` and `e2e explore`/`e2e mcp` do not know it: set the provider in code. Not verified against a live account.

**A hosted Expo device.** Add the `E2E.Expo` package and set `MobileOptions.Provider`:

```csharp
using E2E.Expo;

var provider = new ExpoSimulators(new ExpoSimulatorsOptions
{
    Device = "pixel_9",
    SystemImage = "system-images;android-36;google_apis;x86_64",
});
```

The provider leases hosted iOS simulators and Android emulators from Expo, one per worker slot, runs a build from Expo Build or an app archive on them, and stops the sessions when the run ends. `ExpoSimulatorsOptions` sets the project id, the build, the app archive URL, the device, the Android system image, and the session limits. `SystemImage` is Android only: it picks the system image package the emulator boots (`system-images;android-36;google_apis;x86_64`), with or without `Device`, and is trimmed. A blank `SystemImage` fails the config load with `INVALID_CONFIG`, and a `SystemImage` on an iOS target fails the lease with `INVALID_CONFIG` before any session starts.

`e2e explore` and `e2e mcp` read the same variable. A target with `platform` `ios` or `android` and `E2E_MOBILE_PROVIDER=limrun` leases one Limrun device when the exploration or the MCP session starts, and releases it when that ends: the tool runs the engine's prepare hook as the one session opens and its finish hook as it closes, the hooks the run fixtures run once per test process. Each session leases its own device, a target admits one session at a time, and the lease is also released when a start fails, when the request is cancelled (`e2e explore` exits 130 on Ctrl+C, also while the lease is being taken), when an MCP session reaches its idle or time limit, when the server shuts down, and when the process exits. The release runs within the config's `cleanupTimeout` (30 seconds by default), and an interrupt does not cut it short. `LIMRUN_API_KEY` is redacted from what the tool prints or returns. The tool leaves out `E2E.Expo` (`ExpoSimulators`): set the provider in code for that. A failed release is reported, not lost: `e2e explore` still prints the exploration, with the failure as its error line when the run had no error of its own (status `Failed`, exit 3 or the verdict's code when that is higher; the findings stay; when the run already ended with an issue or an error, only the exit code shows the failed release), except after an interrupt: Ctrl+C exits 130, and a failed release of an exploration that was already running is then a `cleanup` run error (a lease still being taken when `cleanupTimeout` ends is printed as `CLEANUP_TIMEOUT`, and released if it arrives before the command exits), and `close_session` shows a `Cleanup:` line. A release that outlives `cleanupTimeout` is reported as `CLEANUP_TIMEOUT`, and the device then bills until the provider's own limit (`HardTimeout`), so keep that short.

A provider whose service records its devices overrides `IDeviceProvider.RecordAsync(DeviceLease lease, ProviderRecordContext context, CancellationToken ct)`. When an attempt records video, the worker calls it in place of agent-device's screen recording, with the lease as it traveled to the worker: its `Id` and the other `DeviceLease` fields, never what a derived lease class kept on the object `AcquireAsync` returned. The context carries `RunId`, `TargetName`, `AttemptId`, and `Env`. It returns a `ProviderRecording` (in `E2E.Mobile`, with `ProviderRecordContext`, `ProviderRecordingResult`, and `ProviderRecordingStopContext`), as a browser provider's `RecordAsync` does: its `StartedAt`, and `StopAsync`, which either writes a file into the directory it gets and returns `new ProviderRecordingResult { File = "replay.mp4" }` (kept as `video/<file>`), or returns `{ Url, MediaType }` for a recording the service keeps, which the report links. The default returns null, and the engine records with agent-device. A `RecordAsync` that throws fails the start of the video as `ENGINE_FAILURE` naming the provider and the lease; a start that outlives its budget is cancelled, and the recording that comes up anyway is stopped when the session ends. A `StopAsync` that fails keeps the recording, so the end of the attempt stops it once more, and the next attempt on that worker waits for the stop to finish before it records; a stop that cannot finish keeps that attempt from starting. A worker keeps its leased device across attempts: a replacement worker resumes the same agent-device session on the same lease, and the lease is released at run end. A worker without a lease (an engine that did not run its prepare hook) records with agent-device.

Leased devices warm up in parallel before test timing starts. When one slot fails to lease, the run ends before any test: the engine cancels the `CancellationToken` of the slots still leasing and releases every lease it got, including one returned after that cancel, and the error names the first failure and every sibling that failed for its own reason. A provider's `AcquireAsync` gets a `CancellationToken` that aborts on interrupt or once another slot's acquire failed.

A provider that drives its devices without agent-device implements `IDeviceClientSource` as well as `IDeviceProvider`. `MobileEngine` then asks it for the `IDeviceClient` of each session. The client finds its device through `DeviceConnection.Client`, which is the `DeviceLease.Client` the provider returned. This has no upstream counterpart.

A target's `prepare` binds one device per worker slot and hands each worker its `MobileResource` (in `E2E.Mobile`): its `Binding` (the device, daemon, and client configuration), its `Session`, and the `ReceiptDir` the worker keeps its storage cleanup receipts in. `MobilePrepareResult.Resources` holds one per bound slot. The worker data does not travel in the environment: the port's public `MobilePrepareResult` replaced its old `Env` dictionary with `Resources` (a breaking change), and the `E2E_AGENT_DEVICE_POOL_*` variables are gone. A worker started without `prepare`'s data has no `Binding` and acquires a free device of its own.

## Run the app in another language

`MobileContext.SetLocaleAsync("fr-FR")` sets the device's language and region on an iOS simulator or an Android 8.0 or newer device, through agent-device's `settings locale`, and puts the old one back when the test ends. Call it before `App.OpenAsync()`: an iOS app reads its locale at launch (or open the app again with `App.OpenAsync(new MobileAppOpenOptions { Restart = true })`); Android applies it to running apps at once.

```csharp
await MobileContext.SetLocaleAsync("fr-FR");
await App.OpenAsync();
```

- The whole device changes, every app on it. The tag is a BCP 47 language, an optional script, and an optional region (`"fr-FR"`, `"ja"`, `"zh-Hans-CN"`), written in canonical form (`"fr-fr"` is `"fr-FR"`), with a retired code replaced (`"iw-IL"` is `"he-IL"`, `"eng-US"` is `"en-US"`). Anything else (`"en_US"`, a variant, an extension) is `INVALID_ARGUMENT` before any device command. A physical iPhone or iPad, Android older than 8.0, or a device a provider drives through a backend that can't change the locale is `UNSUPPORTED_CAPABILITY`.
- When the attempt ends (a serial group's whole attempt), the engine puts back the locale the device had before the first `SetLocaleAsync`, or resets it when there was none. It restores one locale: on iOS the old `AppleLocale`, which becomes the only language, and on Android the first locale of the system list. A failed restore is the attempt's cleanup failure, is tried again before the next attempt starts, and once more when the worker is disposed, where a failure is a run error and a leased session is not kept for a replacement worker.
- It counts as an action for the transition budget, since Android redraws a running app in the new language.
- An app shows only the languages it ships.

On iOS, launch arguments set the app's language and region for that launch only, and leave the device alone. They are the way on a physical iPhone. Set them in `MobileAppDeclaration.LaunchArguments` (`MobileOptions.App`), one run per language:

```csharp
App = new MobileAppDeclaration
{
    BundleId = "com.example.app",
    LaunchArguments = ["-AppleLanguages", "(fr)", "-AppleLocale", "fr_FR"],
},
```

- As an object, `LaunchArgumentValues = new Dictionary<string, LaunchArgumentValue?> { ["AppleLanguages"] = new[] { "fr" }, ["AppleLocale"] = "fr_FR" }`, the same launch is `-AppleLanguages (fr) -AppleLocale fr_FR`. Declare one of `LaunchArguments` and `LaunchArgumentValues`, not both. A `LaunchArgumentValue` is a string, a finite number below 2^53 in magnitude, a boolean, or a list of strings; a null value leaves its entry out. A name has no leading dash (the engine adds it) and no control characters; spaces inside a name are fine (`"NSSplitView Subview Frames Main"`), a space at either end and any other whitespace are not. And nothing holds a NUL character: a bad shape is `INVALID_CONFIG`, or `INVALID_ARGUMENT` for an `App.OpenAsync()` launch.
- On iOS an entry becomes `-name value` as `NSUserDefaults` reads it: `YES` or `NO` for a boolean, an old-style plist array for a list, quotes around a string the parser could misread (`(draft)`, `a b`, `//cdn`, `-1`). An app that reads `ProcessInfo.processInfo.arguments` takes the list form instead.
- On Android an entry becomes an `am start` extra of the value's type: `--ez` boolean, `--ei` whole number (`--el` beyond Java's `int`), `--ef` fraction, `--es` string, `--esa` list. Apple's arguments (`AppleLanguages`, `AppleLocale`, and the like) in an object fail with `INVALID_CONFIG`, and so does a list `am start` would read back changed: an empty list, an empty item, an item with a comma or a trailing backslash.
- `MobileAppOpenOptions.LaunchArgumentValues` does the same for one `App.OpenAsync()` launch.
- BrowserStack takes `Language` and `Locale` in `BrowserStackDevicesOptions`, for example `fr` and `fr_FR`. Other hosted providers may lack these options.

## Video

With `video` on (see `references/debugging.md`), a local simulator or emulator attempt writes `video/video.mp4` under `.e2e/results/<result>/attempt-<n>/`: agent-device records the whole device screen, not one app, and its segment carries `StartedAt`. Taps show as a touch indicator only when `new MobileOptions { VideoTouches = true }` (off by default, so the recording is the plain screen); with it on, agent-device draws the indicator while the recording stops, a pass that counts against `CleanupTimeout` and can outlast it on a hosted daemon such as Expo Simulators, including for a video `retain-on-failure` then discards. A device provider's own recording ignores it. An iPhone video is built from screenshots at about 15 frames a second. A physical iPhone that `xcrun devicectl list devices` does not list cannot record. A hosted device provider that records its devices (`IDeviceProvider.RecordAsync`) records the attempt instead, and its segment is a file under `video/` or a link. The MAUI DevFlow engine cannot record. A pending agent-device screen-recording stop is shared with later callers and the attempt's cleanup: cancelling one caller's wait does not repeat the stop or discard its completion, a failed device stop is sent again by cleanup, and a cancelled caller still reports cancellation.

### Record a transition

`Screen.StartRecordingAsync(new RecordingOptions { Name = "sheet" })` and `Screen.StopRecordingAsync()` record one span of the device screen as an `.mp4` under `recordings/`, and return the videos (`RecordedVideoFile.Path`, or `RecordedVideoLink.Url` for a hosted device's recording). `Locator.BoundingBoxAsync` gives an element's frame in points on iOS and density-independent pixels (dp) by default on Android (see Coordinates). Start after `app.OpenAsync()`. A recording started after `App.CloseAsync()` ends the device session when it stops, so open the app again after it. Taps show when `MobileOptions.VideoTouches` is `true`, except in a device provider's own recording. The test's `video` must be off: a start while it records is `UNSUPPORTED_CAPABILITY`.

## A MAUI app with DevFlow

A .NET MAUI app can be driven through the [MAUI DevFlow](https://github.com/dotnet/maui-labs/tree/main/src/DevFlow) agent instead of agent-device. The agent is an HTTP server inside the app, so no Node is needed, and every control reports its `AutomationId`. Add `Microsoft.Maui.DevFlow.Agent` to the app and register it in `MauiProgram.cs`:

```csharp
#if DEBUG
builder.AddMauiDevFlowAgent();
#endif
```

Then add the `E2E.Mobile.DevFlow` package to the tests and set `MobileOptions.Provider`:

```csharp
using E2E.Mobile.DevFlow;

var provider = new DevFlowAgents(new DevFlowAgentsOptions { AppName = "MobileApp" });
```

Launch the Debug build of the app on a simulator or emulator yourself, then run the tests. The provider finds the agent through the DevFlow broker when one runs (`maui devflow list` shows it), else on port 9223; `DevFlowAgentsOptions.Port` names a port outright. It waits up to `ConnectTimeout` (60 seconds) for the agent, checks that it runs the target's platform and app, and holds the agent's mutation lease while the run lasts. The sample turns this on with `E2E_MOBILE_PROVIDER=devflow`:

```bash
# In one terminal: build, install, and launch the app, and leave it running.
# Run it from the project folder: from another folder, `--project` fails with MT0069.
(cd samples/MobileApp && dotnet run -f net11.0-ios --device <UDID>)
# `dotnet run -f net11.0-ios --list-devices` lists the ids. In another terminal:
E2E_MOBILE_PROVIDER=devflow E2E_DEVFLOW_APP=MobileApp dotnet test samples/MobileApp.E2ETests
```

To change the app while you fix a test, start the app with `dotnet watch` in place of `dotnet run`. Hot reload applies each edit to the running app, with no reinstall and no relaunch:

```bash
# Terminal 1, from the app's folder: build, install, launch, and apply each edit.
(cd samples/MobileApp && dotnet watch -f net11.0-ios --device <UDID>)
# Terminal 2: run one test against the running app.
E2E_MOBILE_PROVIDER=devflow E2E_DEVFLOW_APP=MobileApp dotnet test samples/MobileApp.E2ETests --filter "FullyQualifiedName~<Class>.<Method>"
```

Edit the app. When `dotnet watch` prints `C# and Razor changes applied` (it prints this for a XAML edit too), run terminal 2 again. A coding agent can start `dotnet watch` with `--non-interactive`, so it never waits for a key. If `dotnet watch` says it cannot apply an edit, restart it.

Hot reload does not reset the app. It is the same process, so the screen, the typed text, and the counters stay as the last test left them, and the next test starts from that state. A test that needs a clean start must navigate there itself, or you restart `dotnet watch`. The device tests that background or relaunch the app stay inconclusive, as above.

`e2e explore` and `e2e mcp` also run with `E2E_MOBILE_PROVIDER=devflow`. Their first launch of the pinned app attaches to the running app instead of relaunching it, and the session holds the agent's mutation lease until it closes.

Limits of the preview: the tests attach to the running app, so `App.Members<MobileApp>().InstallAsync()`, `App.OpenAsync()` with `Restart = true`, `Screen.NavigateAsync` for a deep link, `HomeAsync`, `AlertAsync`, permissions, and orientation fail with `UNSUPPORTED_CAPABILITY`. Open the app without `Restart = true`. `SetAppearanceAsync` changes the app's theme, not the device's. The agent exists only in Debug builds. On Android, forward the agent's port first (`adb forward tcp:<port> tcp:<port>`), and `adb reverse tcp:19223 tcp:19223` before the app starts if a broker runs.

## Known limits

- A device node exposes only `label`, `resource-id`, `class`, `placeholder`, and Android's `content-desc` through `GetAttributeAsync()` and `ToHaveAttributeAsync()`. `label` is the accessibility label: on iOS the device's own label (a folded Compose placeholder stays in it), on Android the content description, else the node's text; an Android field showing only its hint has no `label`. `resource-id` is the test id, `class` is the Android class or the iOS element type without `XCUIElementType`, `content-desc` is Android only. On an iOS device cloud serving an Appium page source, `resource-id` and `label` can each return the other's value.
- Compose Multiplatform reports no placeholder on iOS: an empty field appends the text it draws to its label (`Name, Ada Lovelace`) over one `StaticText` child. For an empty (no value), editable, non-secure iOS field that reports no placeholder of its own, whose only child is a `StaticText` with no children, and whose label is a non-empty name, then `, `, then that child's text (`Name, Ada Lovelace`), that text is the field's `Placeholder`, the child is left out of the tree, and the name is the label before `, ` (a non-empty `ContentDescription` stays the name, and that label is then the `Text`). A field of any other shape keeps its label and children as reported. So `GetByPlaceholder("Ada Lovelace")` finds such a field and `GetByText("Ada Lovelace")` does not.
- `FillAsync` and `ClearAsync` read the field again before typing into it, and refuse anything that is not an editable field with `UNSUPPORTED_CAPABILITY`, a button or a text view included. An iOS `other`, the type of an element the platform did not classify, is typed into when it holds a value or only text, since a custom-drawn field (Compose Multiplatform, Flutter) can read that way; an `other` with no value and no children, such as a React Native `Pressable`, or one that holds a control, stays refused. Typing into a button or a text view that worked before now fails. A `FillAsync` value with a line break on an iOS single-line text, search, or secure field is `UNSUPPORTED_CAPABILITY` too, where typing it would press Return. Nothing is sent.

On the native iOS runner, pass the digits and let the field format them. For a string of two or more digits (`0` to `9`), `FillAsync` waits 80 ms between digits unless the field is secure or the value is a `Secret`, so a live phone or currency formatter keeps each edit. Check the formatted value the app displays with `Expect(...).ToHaveValueAsync`. A fill whose timeout cannot cover those delays fails with `NOT_ACTIONABLE` before anything is typed. A device leased from BrowserStack, TestMu AI, or Revyl types through the provider and keeps its own pace.
- On iOS, a plain React Native `View` has no children in the tree, so `Filter(has: ...)` on it and queries scoped to it match nothing, while `Filter(hasNot: ...)` keeps every such row, including one you meant to exclude. Scope to the screen's `ScrollView` (`Screen.Members<MobileScreenMembers>().Locator("role=scroll-area")`), or give the children test ids.
- `Locator.PressAsync` takes `Enter`, `Space`, `Backspace`, or one character, sent through the soft keyboard. A field that is not focused is tapped first, for `Enter` as for a character, so the keyboard is up. A tap cannot focus a disabled text field, so `Locator.PressAsync` with a character, `Space`, or `Enter` on one without focus is `ACTION_FAILED`. Other named keys and every modifier fail with `UNSUPPORTED_CAPABILITY`. `Backspace` is also `UNSUPPORTED_CAPABILITY` on a control that is not an enabled, editable text field, on an Android device from BrowserStack, TestMu AI, or Revyl, and on Revyl iOS, where typing into the focused field fails at all: `FillAsync` the shorter text there.
- `CheckAsync` and `UncheckAsync` need a `checked` state in the tree. Switches report one on both platforms, and so does a native Android `CheckBox`; a React Native checkbox or radio reports one only when the app sets `accessibilityState.checked`. A control with no state fails with `UNSUPPORTED_CAPABILITY`, so tap it instead. After the tap, both read the control again until it reports the new state and fail with `ACTION_FAILED` when it does not change before the timeout; the tap is never repeated, since a second one would flip the control back. A toggle that stood among lookalikes, or that the read cannot find again, passes unconfirmed, so give a toggle whose label or bounds change with its state a unique test id, and `TapAsync` one that asks for confirmation before it changes. `UncheckAsync` on a checked radio fails with `ACTION_FAILED` before the tap: only another radio in its group clears it.
- On an Android build with no shell command for the clipboard service (the Android 16 emulator is one), `MobileContext.ClipboardAsync()` and `MobileContext.SetClipboardAsync(text)` fail with `UNSUPPORTED_CAPABILITY`. To check a copy, paste into a field and read the field back.
- `Locator.DoubleTapAsync` and `Screen.DoubleTapAtAsync` on iOS are two taps about 285 to 335 ms apart. Give a double-tap detector a window of 350 ms or more.
- Android needs `adb` from the Android SDK Platform-Tools on `PATH`, locally and for the Limrun tunnel.
- Building the sample iOS app needs `-p:ValidateXcodeVersion=false` when the installed Xcode is newer than the one the .NET iOS pack expects.
- Agent steps on a device are slower than in a browser. Raise `StepTimeout` to 90 seconds. The 30 second default timed out a two-field step.
- A ref belongs to the agent-device capture it came from, and every action pins it there (`@e4~s7`), so agent-device refuses a ref once a newer capture supersedes it. An action on a node that a newer capture replaced never acts on a different element: a test's action waits for a screen that the last action changed (see Transition waits below), and a node the fresh capture no longer lists is a retryable `NODE_STALE`, so the locator resolves again within its timeout. A `target_still_moving` refusal that reports `dispatched: no` is a retryable `NODE_STALE`. `FillAsync` and `ClearAsync` read the field again before typing: a field the fresh capture no longer lists, a changed input purpose or secure, disabled, or hidden state, or an incomplete capture is a retryable `NODE_STALE` before anything is typed; a node that cannot take text is `UNSUPPORTED_CAPABILITY`. `Locator.DragToAsync` between nodes located in separate captures takes both from the newest capture.
- An input that outlives its timeout. A tap, fill, key, swipe, or `Back` gets the `actionTimeout` (30 seconds by default). If the device doesn't answer in time, the step fails with `ACTION_MAY_HAVE_COMMITTED` and isn't retried: the input may have landed. A pending tap, double tap, focus, check or uncheck (and the tap that dismisses a keyboard tip) is cancelled when the step stops waiting for it or the run is interrupted; input already sent to the device may still finish. An input the timeout ran out before (its target was still settling) isn't sent and fails with `OPERATION_TIMEOUT`. A long press that holds at least as long as the time left is refused before it's sent, as `NOT_ACTIONABLE`: raise the `actionTimeout`. A locate (the snapshot a locator or `Expect` takes), an observation, and a screenshot run within the timeout of the call that takes them, so a device that stops answering fails the step with `ACTION_FAILED` (the engine's `OPERATION_TIMEOUT` as its `InnerException`) instead of holding it until the test timeout. `WaitForAsync`, `Expect`, and `ToHaveScreenshotAsync` give their last read extra time, up to their slowest read so far and within the test timeout, so a screen that shows up during it still passes. An element that never shows up still fails as a locator timeout. Another command a timeout or a cancel abandoned can outlive its caller, so the next attempt on that device waits for it to settle before it starts (within the launch timeout, which fails the start as cancelled when it runs out).
- Test steps don't settle, except `Screen.BackAsync` and `scrollIntoView` drags. `Expect` verifies the other steps, and the transition waits handle controls that are still arriving. A screen swipe in a test waits out the remaining `TransitionMilliseconds` budget, and so does a test's `TapAt`, `DoubleTapAt`, or point-to-point swipe chosen blind, with no screen read since the last action. `Screen.Keyboard.IsShownAsync()` doesn't count as a read, and point actions don't compare layouts. Inside `Screen.ScrollUntilVisibleAsync()`, repeat swipes cap that wait at 500 ms. A replayed `scroll_to({ text })` uses the same cap once a complete screen read shows a new page of content; a small change, such as one line, does not count. Swipes on a specific list and later taps still use `TransitionMilliseconds`. The agent's actions settle first, because it reads the screen right after acting. Replayed actions use the same `TransitionMilliseconds` waits as test actions. `Screen.BackAsync` settles too, as `MobileOptions.Settle` says. The engine tells the two apart by the `OperationContext` of the call (`OperationContext.Test` or `OperationContext.Agent`). `ActionOrigin` is obsolete and goes in the next release. On iOS, a test's `focus` can wait for the remaining transition time while focus settles, including on the same text field when it has not moved, and a field already focused is not tapped again, so the caret stays.
- `ScrollToAsync(edge)` drags from the middle of the node's box, or of the screen on `Screen`, up to three drags between two reads, until a read after a drag matches the one before it. agent-device waits for the content to rest before each read, and a `progressbar` or `status` node does not count. A list of 45 screens takes about 22 s on an Android emulator and 50 s on an iOS simulator, so give a very long list a longer `Timeout`. The last drag runs past the edge, so `Top` on a list with pull-to-refresh refreshes it.
- `SwipeAsync` scrolls the smallest visible scroll container under the screen's center, or the whole screen, by `Distance` of that box along `Direction`; a node swipe runs across the node's own box. Each touch drag lasts `Duration`, whole milliseconds from 16 through 10000; larger distances than 0.65 of the container split into equal drags. See Scrolling below.
- `ScrollIntoViewAsync` drags an element clipped at the top or bottom edge of its nearest scroll container toward the middle. A node `SwipeAsync` runs inside the node's box cut off above the soft keyboard, as `ScrollToAsync` does, and fails with `ACTION_FAILED` before anything is sent when the keyboard covers the whole node or is up with unknown bounds.

## Transition waits

`TransitionMilliseconds` (500 by default) is how long a test step may wait after the last action for the screen to finish changing before it acts on a control. Raise it for slower transitions, or set it to `0` to turn off transition waits; `0` does not turn off the 2-second checks after an Android launch or a gesture.

- Once `TransitionMilliseconds` have passed since the last action, a test acts on a control right away, unless a 2-second check below applies.
- Within it, a test acts right away only when the screen and the control stay in the same place and keyboard visibility is unchanged. Text that changes in place, such as a counter or a status label, and changes inside the keyboard don't count as a screen change. A transition can start shortly after a tap, so back-to-back actions wait about 100 ms after the previous one and read the screen again.
- When the screen changes (a pushed screen, a sheet, a dismissed alert, the keyboard opening or closing), the action waits out the rest of `TransitionMilliseconds` and reads the screen again, even for a control that stayed in place, such as a tab bar button.
- `FillAsync`, `ClearAsync`, and a swipe on a control always read the screen fresh before acting.
- On Android, the first action on a control after `App.OpenAsync()` or `Screen.NavigateAsync()` waits up to about 2 seconds for the screen to stop moving, then goes ahead on the latest screen. Any other action first, including `FillAsync`, `ClearAsync`, a screen swipe, or a point tap, skips this check.
- After a gesture that can leave the screen scrolling (a swipe, `Screen.ScrollUntilVisibleAsync()`, `ScrollIntoViewAsync()` when it scrolled, or a `position` tap, click, or locator screenshot that scrolled its target into view), the next action on a control runs the same check for up to about 2 seconds. `ScrollToAsync()` does not trigger it.
- Live agent steps skip these waits and use `MobileOptions.Settle` instead. Replayed actions use the same waits as test actions.

## Scrolling

- A scroll container is a visible scroll view, table, collection view, Android list (`RecyclerView`, `ListView`, `GridView`), or any view Android marks as scrollable.
- Screen swipes scroll the smallest scroll container under the screen's center, or the whole screen if none is there. A vertical screen swipe can still hit a horizontal carousel under the center, except Android's `HorizontalScrollView`. When that happens, call `locator.SwipeAsync()` on the vertical list instead.
- `scrollIntoView` drags an element vertically toward the middle of its nearest scroll container when the top or bottom edge cuts it off. An element taller than its container moves only until it fills the container.
- Elements already inside their container don't move, even if a sticky header or footer covers them. Elements outside a scroll container don't move either, and a list already at the top won't trigger pull-to-refresh.
- `scrollIntoView` moves elements vertically only, so horizontally clipped elements stay put. On iOS, an element inside a horizontal carousel targets the carousel instead of the vertical list around it and doesn't move.
- An element behind the soft keyboard counts as clipped and scrolls above the keyboard, unless the device reports no keyboard bounds.
- Device tests need a device. Keep them out of CI, for example with the `RealModel` category (`dotnet test --filter "TestCategory!=RealModel"`).
- Android can report `Android snapshot helper returned insufficient foreground app content`, and iOS can report that the app is not running: agent-device could not read the screen yet, often an app still loading after a cold start. On iOS this only counts until the first readable screen after `App.OpenAsync()`, `RestartAsync`, or `Screen.NavigateAsync`, as on a physical iPhone that is still launching the app; an app that exits later fails at once. A waiting locator action or `Expect` waits through it, as for an element not there yet. If the screen is still unreadable when the wait runs out, the step fails with this message. Immediate reads such as `CountAsync` and `IsVisibleAsync` see no matches instead, so `Not.ToBeVisibleAsync` can pass while the screen is unreadable, including on an app that crashed before it rendered. An observation, such as the agent's next turn, fails on it at once.

## Mobile experimental (`E2E.MobileExperimental`)

> **Experimental.** The API and behavior can change in any release, including a patch. Use `E2E.Mobile` for production suites, and pin the experimental packages to an exact version.

`E2E.MobileExperimental` ports upstream's `@e2e-dev/mobile-experimental`: a managed driver for iOS simulators, iPhones and iPads, Android emulators and phones, and apksim, with no daemon and no Rust toolchain. The engine package holds `MobileEngine` (`MobileEngine.Create(MobileOptions)` returns `Engine<MobileResource>`), the `Device` members on `context`, `MobileApp`, `MobileKeyboard`, `MobileScreenMembers`, and the `DeviceSession` behind `Device.UnstableRaw`. It is the mobile engine of the `E2E.MobileExperimental.NUnit`, `E2E.MobileExperimental.XUnit.V3` and `E2E.MobileExperimental.TUnit` `MobileAppTest` base classes.

- Set `MobileOptions` (`Platform`, `Device`, `Session`, `Snapshot`, `Coordinates`, `Settle`/`SkipSettle`, `Transition`, `VideoTouches`, and `App` as `MobileAppOptions` with `BundleId`, `AppPath`, `LaunchArguments`/`LaunchArgumentValues`, `Permissions` as `LaunchPermissions` and `LinkBase`). `MobileAppTest` builds them from `targets[0]` of `e2e.config.json`; override `CreateMobileOptions()` to change them in code.
- `MobileAppTest` does not install or open the app by itself: call `App.OpenAsync()` at the start of a test and `App.CloseAsync()` to end it. The device members are on `MobileContext` (`context.Members<Device>()`).
- `E2E_DEVICE` names one device for the engine (a simulator or emulator name, UDID, Android serial, or `apksim:<instance>`); `MobileOptions.Device` is the pool of devices the target may drive. A run holds its devices until it ends.
- Agent tools are `MobileTools` in `E2E.MobileExperimental`: `Create(engines)` (`open_app`, `alert`), `TvTools(engines)` (`tv_remote`), `FoldTools(engines)` (`fold`), and `UnstableDeviceSession(engines)`, the `DeviceSession` for a custom tool. Build them over the engine the test runs: on `MobileAppTest`, override `AgentTools` with `MobileTools.Create(CreateEngineDefinition()!)`. The docs page is [Mobile experimental](/get-started/mobile-experimental/).

On Android, a text field with no description of its own is named by its hint, also once it holds text (`GetByLabel("Email")`). A `SeekBar` or a Compose `Slider` has its position as its value (`30`), an image that takes taps has the role `button`, and the message of a toast is on the screen for as long as it shows.

### iPhones and iPads

A physical iPhone or iPad runs signed code only, so the engine signs its runner with your Apple Development certificate. It finds the team in your keychain; with certificates of several teams, it takes the one whose provisioning profile fits the phone best, and otherwise the newest certificate. Without a certificate, sign in under Accounts in Xcode's settings and create one under Manage Certificates. Simulators ignore these variables:

| Variable | What it does |
| --- | --- |
| `E2E_IOS_TEAM_ID` | The team that signs: 10 capital letters and digits, under Membership details at developer.apple.com/account |
| `E2E_IOS_BUNDLE_PREFIX` | Start of the runner's bundle ids. Default: `dev.e2e.` and the team id in lowercase |
| `E2E_IOS_ALLOW_PROVISIONING_UPDATES` | `1` or `true` lets Xcode register the phone and create provisioning profiles in the team's account. Off by default |

### iOS locators

A SwiftUI `Menu` is a `button` in locators. Tapping a menu in a `List` presses its trigger inside the row.

### Android apps without an emulator (apksim)

`apksim`, part of Google's Android CLI, runs an APK as a process on macOS or Linux. Name an instance to use it, e.g. `Device = ["apksim:demo"]` or `E2E_DEVICE=apksim:demo`. Download it once with `ANDROID_CLI_APKSIM=1 android apksim -- instances`; the first install creates the instance, and each instance has its own apps and runs one at a time.

> **Warning:** the app runs as you, with no sandbox: it can read and write your files. Run only APKs you trust. The engine never picks an instance by itself, so set `device` or `E2E_DEVICE`.

The app does not inherit the runner's environment: API keys and CI tokens there are not passed to it. It gets `HOME`, `PATH`, the user, temp and locale variables, `JAVA_HOME`, the Android SDK paths, and names starting with `XDG_` or `DROIDSIM_`. apksim says less of a screen than Android (no headings, `tab` role, hints or slider values; classic views omit checked/selected, so `CheckAsync()` is refused and `IsCheckedAsync()` is false; field text is held back until focus; `sensitive` input is refused, and a crashed app writes typed text to `~/.apksim/run/<instance>/last_crash.txt`). It has no home screen, lock, biometrics, clipboard, Wi-Fi or airplane mode, locale, video, or saved app state; every permission is granted and none can be denied. Use an Android emulator for passwords and other secrets.

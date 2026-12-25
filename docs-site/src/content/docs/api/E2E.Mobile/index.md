---
title: "E2E.Mobile"
description: "Public types in the `E2E.Mobile` namespace."
editUrl: false
sidebar:
  label: "E2E.Mobile"
---

[API reference](/api/)

Public types in the `E2E.Mobile` namespace.

## Classes

| Type | Summary |
| --- | --- |
| [AgentDeviceDaemon](/api/E2E.Mobile/AgentDeviceDaemon/) | The agent-device daemon the engine talks to, and the checks that fail early with a clear error: Node 22.12 or newer on the path, the pinned agent-device, a daemon that speaks the RPC protocol this client was written for. agent-device is a Node program, so a local daemon needs Node at run time. The daemon is started the way agent-device's own CLI starts it, by running one cheap command, and it keeps running after that command exits. |
| [AgentDeviceError](/api/E2E.Mobile/AgentDeviceError/) | A failure the agent-device daemon reported: a stable Code (SESSION_NOT_FOUND, COMMAND_FAILED) and a details bag the failure itself declared (reason, hint, runnerErrorCode, dispatched). This is agent-device's AppError. |
| [AgentDeviceErrors](/api/E2E.Mobile/AgentDeviceErrors/) | agent-device's normalizeAgentDeviceError, reduced to the code and message the engine reads. |
| [AgentDeviceRpcClient](/api/E2E.Mobile/AgentDeviceRpcClient/) | The client for an agent-device daemon over HTTP JSON-RPC 2.0: POST /rpc with method agent_device.command and params { session, command, positionals, flags, meta }, answered by { ok, data } or by a JSON-RPC error whose data carries the daemon's code, hint, and details. The protocol is not a documented public one: it was read from agent-device's code and checked against a running 0.21.22 daemon (GET /health, devices, boot, close, session_list, prepare, snapshot). It can change between versions, so Pinned is exact. |
| [AgentDeviceSelector](/api/E2E.Mobile/AgentDeviceSelector/) | agent-device selector support for the selector locator expression: screen.Locator("id=save role=button") and the structural hint on every observed node. The parsing and term rules are agent-device's own (parseSelectorChain, listSelectorChainMatches); matching runs against the projected snapshot, one immediate pass, every match returned, and strictness stays with the runner. |
| [AgentDeviceVersion](/api/E2E.Mobile/AgentDeviceVersion/) | The agent-device this package pins exactly: the version every client speaks. |
| [CoordinateLabel](/api/E2E.Mobile/CoordinateLabel/) | The unit agent-device labels a capture's geometry with on Android: dp with the display density it divided by, or px when it read none. Upstream's coordinates of CaptureSnapshotResult and CaptureScreenshotResult. |
| [DaemonEndpoint](/api/E2E.Mobile/DaemonEndpoint/) | Where one agent-device daemon answers: its base URL and the bearer token it expects, when it wants one. A daemon whose metadata advertises agent-device's socket transport (SocketPort) answers newline-delimited JSON on the TCP loopback port instead of HTTP; BaseUrl still names its loopback origin. |
| [Device](/api/E2E.Mobile/Device/) | The device members a mobile context adds: deterministic device management this engine contributes, read as context.Members&lt;Device&gt;() and as the deprecated device alias. It is not an agent tool. A test calls these directly to arrange or assert device state. Every method reads the cancellation token of its own call, so a fixture follows a harness from the test body into its teardown, and records a step through EngineStepFactory when the extension built it. Upstream's MobileContextMembers (mobile/device.ts). |
| [DeviceBindings](/api/E2E.Mobile/DeviceBindings/) | What one worker slot drives, and how it travels from prepare to the worker's start. Every way a pool comes by devices (a configured list, the booted devices it discovered, the leases a provider granted) ends in one SlotBinding per slot, read through one environment variable whatever produced it. |
| [DeviceClientConfig](/api/E2E.Mobile/DeviceClientConfig/) | What the engine hands to a client: the session, and where and how to reach the daemon. |
| [DeviceCommand](/api/E2E.Mobile/DeviceCommand/) | One daemon request: the command, its positional arguments, its flags, and the structured input a few commands take beside them. |
| [DeviceCommands](/api/E2E.Mobile/DeviceCommands/) | The translation of a client call (namespace.method with its options object) into the command, positionals, and flags the daemon takes on agent_device.command. Upstream's client does it in minified writers that read each command's input. The commands here are the ones the port calls so far; a method not listed is refused until the code that calls it lands. The flag names are the daemon's own: the ones its CLI accepts. |
| [DeviceConnection](/api/E2E.Mobile/DeviceConnection/) | How a worker's agent-device client reaches its device: which daemon, and with what configuration. |
| [DeviceDaemon](/api/E2E.Mobile/DeviceDaemon/) | An agent-device daemon other than the local one. |
| [DeviceErrors](/api/E2E.Mobile/DeviceErrors/) | Translation of agent-device failures onto the engine error contract. OPERATION_TIMEOUT is never produced here. In the contract it means the harness budget expired, which RunCommandAsync&lt;T&gt; already reports as cancelled, and core replaces its message with a bare operation timed out. A timeout agent-device itself reports (a simulator boot, the runner connecting, an app launch) is a device-side fault whose text is the diagnosis, so it stays ENGINE_FAILURE and keeps its message and hint. |
| [DeviceKeyboard](/api/E2E.Mobile/DeviceKeyboard/) | Keyboard: input to the focused field. Each call is a recorded step labelled without the typed text, so typed input never reaches the report. |
| [DeviceLaunchArguments](/api/E2E.Mobile/DeviceLaunchArguments/) | What a device does with launch arguments (upstream's mobile/src/launch-arguments.ts: launchArgumentsForOpen, assertLaunchArgumentsFor, launchArgumentList, checkLaunchArguments, appleUserDefaults). .NET-only holder name: C# has no free functions. |
| [DeviceLease](/api/E2E.Mobile/DeviceLease/) | One leased device, as AcquireAsync returns it and ReleaseAsync gets it back. A provider may derive from it and keep further fields: release gets that same object, while only the declared fields travel to the worker. |
| [DeviceLinks](/api/E2E.Mobile/DeviceLinks/) | The links a device opens: the link navigate (app.open(path), the agent's navigate verb) opens under app.linkBase, the scheme rule device.OpenLinkAsync applies, the label a link enters the report under, and the guard that keeps a link out of device.OpenAppAsync. Upstream's links.ts. &lt;p&gt; The runner's own rule first demands an app URL, which a device engine never declares, and admits http(s) alone, where a device link is any app's custom scheme. So the check here is a list of refused schemes: the ones that read local content or inline a document, and the browser wrappers (view-source:file:..., blob:, filesystem:) that carry one inside. &lt;/p&gt; |
| [DeviceMethods](/api/E2E.Mobile/DeviceMethods/) | The client methods the engine calls, named as upstream's client names them. |
| [DevicePermissions](/api/E2E.Mobile/DevicePermissions/) | The names agent-device knows the permissions and their states by. |
| [DevicePool](/api/E2E.Mobile/DevicePool/) | The devices one target drives: one simulator or emulator per worker slot, each under its own agent-device session. A named device is a pool of one and a list a pool of many. With no device the pool is every booted device of the platform no other agent-device session holds, discovered in prepare. A IDeviceProvider leases one hosted device per slot instead. Prepare binds one SlotBinding per slot, warms each once per run before any worker exists, and hands the bindings to the workers through the run's environment. |
| [DeviceReleaseContext](/api/E2E.Mobile/DeviceReleaseContext/) | Handed to release, once per lease at the end of the run. |
| [DeviceRequest](/api/E2E.Mobile/DeviceRequest/) | What the engine asks a provider for: one device for one worker slot of a run. |
| [DeviceSelection](/api/E2E.Mobile/DeviceSelection/) | The fields agent-device commands select a device by: the platform, then one of a name, a simulator UDID, or an Android serial. |
| [DeviceSession](/api/E2E.Mobile/DeviceSession/) | One attempt's session with the device, exposed to the runner as the contract's session. .NET-only view: upstream's engine hands the harness the AgentDeviceSurface's methods through defineEngine (observe, locate, perform, keyboard, session hooks, artifacts), and the port's IEngineSession is that same set as one object. It holds no state of its own beyond its Device fixture: every call goes to its MobileSurface, which owns the client, the device, observation, locate, and input, as upstream's surface does. |
| [DeviceStorageContext](/api/E2E.Mobile/DeviceStorageContext/) | Context passed to a device provider's storage hooks in the worker process. Upstream's DeviceStorageContext. |
| [DeviceSupport](/api/E2E.Mobile/DeviceSupport/) | Shared helpers for the device engine: error constructors, filenames, PNG headers, gestures, the screen location and size. |
| [FoldPoses](/api/E2E.Mobile/FoldPoses/) | The names agent-device knows a hinge pose by. |
| [ForegroundApp](/api/E2E.Mobile/ForegroundApp/) | The app the session is on. |
| [InstallAppOptions](/api/E2E.Mobile/InstallAppOptions/) | How InstallAppAsync puts a build on the device. |
| [InstalledApp](/api/E2E.Mobile/InstalledApp/) | What an install put on the device, as agent-device identified it. |
| [MobileApp](/api/E2E.Mobile/MobileApp/) | The app of a mobile target: what the engine adds to core's App, read as app.Members&lt;MobileApp&gt;(). Upstream's MobileApp (mobile/fixtures.ts), which extends core's App with builds; a C# object takes no members at run time. |
| [MobileAppDeclaration](/api/E2E.Mobile/MobileAppDeclaration/) | The app a device target tests: an installed app by BundleId, or a build by AppPath. Upstream reads these from the target's app; the port has no target config for a device yet, so App carries them. |
| [MobileAppOpenOptions](/api/E2E.Mobile/MobileAppOpenOptions/) | What App.OpenAsync(options) takes on a device. A fresh launch of the pinned app carries the target's app.launchArguments and app.permissions unless these replace them. Upstream's MobileAppOpenOptions (mobile/fixtures.ts). |
| [MobileContext](/api/E2E.Mobile/MobileContext/) | The context a MobileEngineAdapter builds for a mobile target: the app on one device, with the deterministic device management of that device flat on it: context.SetLocaleAsync(...), context.HomeAsync(). Metadata names the device. Each call is a context.&lt;method&gt; step. The app's builds are app.Members&lt;MobileApp&gt;(), the screen's viewport and selector are screen.Members&lt;MobileScreenMembers&gt;(), the keyboard is screen.Keyboard, and app lifecycle is App.OpenAsync() and App.CloseAsync(). Upstream's MobileContext (mobile/fixtures.ts). A contract-v2 mobile handle returns the core Context, whose same device members are Device via context.Members&lt;Device&gt;() and the deprecated device alias. |
| [MobileEngine](/api/E2E.Mobile/MobileEngine/) | The agent-device engine for e2e: a mobile body built as Engine&lt;T&gt; (MobileWorkerData), validated by the same rules and graded by the same capabilities as any other engine. Upstream's mobile() in @e2e-dev/mobile engine.ts; it contributes the Device members on context and as the deprecated device alias, the way the browser engine contributes browser. .NET-only holder name: C# has no free functions. A worker owns one MobileSurface per worker (MobileWorkerScope) over the MobileRuntime every worker shares, as upstream's buildEngine assembles its engine over a MobileRuntime (worker.ts) whose startWorker drives an AgentDeviceSurface (surface.ts). MobileEngineAdapter remains the in-tree IEngine the fixture hosts and the standalone hosts still start sessions on, until #4431 moves them and retires MobileEngineAdapter. |
| [MobileEngineAdapter](/api/E2E.Mobile/MobileEngineAdapter/) | The agent-device engine for e2e: a mobile body that implements the core engine contract, one device session per worker, over an IDeviceClient. A test launches the pinned app with app.open(), which is the fresh launch of the pinned app. The device is a simulator, an emulator, or a connected phone, named by the options, discovered, or leased from an IDeviceProvider. |
| [MobileFinishInfo](/api/E2E.Mobile/MobileFinishInfo/) | What FinishAsync is given, once per run and target, after the last worker ended. |
| [MobileFixtures](/api/E2E.Mobile/MobileFixtures/) | What a context on a MobileEngineAdapter holds beside App: its Context (the app on the device, with the device's members flat on it), its Screen, and the app's builds as App. Read it from context.Members&lt;MobileFixtures&gt;() after a typed LaunchAsync&lt;T&gt;. Upstream's MobileFixtures (mobile/fixtures.ts); a handle's extension adds the same Device members as context.Members&lt;Device&gt;() and as the deprecated device alias. |
| [MobileKeyboard](/api/E2E.Mobile/MobileKeyboard/) | The keyboard of a phone's screen: core's keyboard with IsShownAsync() beside it. Upstream's MobileKeyboard (mobile/fixtures.ts). |
| [MobileLaunchOptions](/api/E2E.Mobile/MobileLaunchOptions/) | Engine-specific settings of one mobile client, as upstream's MobileLaunchOptions (engine.ts): the overrides of a context or launch, or a launch's settings. |
| [MobileMetadata](/api/E2E.Mobile/MobileMetadata/) | What context.Metadata names about the device a mobile context drives. Upstream's MobileMetadata (mobile/device.ts). |
| [MobileNavigateOptions](/api/E2E.Mobile/MobileNavigateOptions/) | What Screen.NavigateAsync(url, options) takes on a device. Upstream's MobileNavigateOptions (mobile/fixtures.ts). |
| [MobileOptions](/api/E2E.Mobile/MobileOptions/) | Options of the device engine: which devices it drives and how. At most one of Device, Devices, and Provider is set. |
| [MobilePrepareInfo](/api/E2E.Mobile/MobilePrepareInfo/) | What PrepareAsync is given, once per run and target, before any worker exists. |
| [MobilePrepareResult](/api/E2E.Mobile/MobilePrepareResult/) | What prepare reports back: the workers the target can use, and the environment its workers read. |
| [MobileScreenMembers](/api/E2E.Mobile/MobileScreenMembers/) | What a mobile target adds to screen, read as screen.Members&lt;MobileScreenMembers&gt;(): the screen's viewport and an agent-device selector. Upstream's MobileScreenMembers (mobile/fixtures.ts); the other members of upstream's MobileScreen are core Screen members here (NavigateAsync, BackAsync, and Keyboard). |
| [MobileStartInfo](/api/E2E.Mobile/MobileStartInfo/) | What a worker's start is given: which target and worker slot it serves, and the environment prepare left. |
| [MobileTargetEngine](/api/E2E.Mobile/MobileTargetEngine/) | Builds the MobileEngineAdapter of an ios or android config target, for e2e explore and e2e mcp. There is no upstream counterpart: upstream's config holds a live engine handle, provider included. The target's platform and its app.bundleId or app.appPath decide the engine, as for the NUnit and xUnit adapters; E2E_MOBILE_DEVICE names the simulator or emulator, and E2E_MOBILE_PROVIDER names a hosted provider, which the host supplies. The engine leases the hosted device when its session opens and releases it when the session closes. |
| [MobileTools](/api/E2E.Mobile/MobileTools/) | Agent-side tools for device targets. Everything a model plans through beyond the grammar verbs the engine already unlocks (tap, type, scroll, screenshot, tap_at, swipe_at) lives here: opening another app and system alerts. Each tool is scoped to the platforms of the engines it was built from, so a mixed suite never offers it on a browser. |
| [MobileWorkerData](/api/E2E.Mobile/MobileWorkerData/) | What MobileEngine's Prepare hands one worker's Start (upstream's MobileWorkerData, mobile/src/bindings.ts): the run and target the worker belongs to, its slot, and the environment the pool's binding of the target travels in. .NET-only shape: upstream's worker data is the slot's resource itself; this port's pool keeps its bindings behind Variable, so the worker data names them. |
| [NormalizedAgentDeviceError](/api/E2E.Mobile/NormalizedAgentDeviceError/) | An error in agent-device's normalized form: its code and its message. |
| [PointScale](/api/E2E.Mobile/PointScale/) | How rectangles in logical points map to image pixels: by the image's width over PointWidth, by a Density on an image of Screen at that density, or as they are on an image at least the size of the Screen. Upstream's PointScale union of png.ts, as a closed set of records. |
| [PointScale.ByDensity](/api/E2E.Mobile/PointScale.ByDensity/) | The image is Screen at Density, with the screen at its top left. |
| [PointScale.ByWidth](/api/E2E.Mobile/PointScale.ByWidth/) | The image's width over PointWidth; without a positive one, the rectangles are in image pixels. An image turned 90 degrees from the PointWidth by PointHeight screen is masked at both turns. |
| [PointScale.Physical](/api/E2E.Mobile/PointScale.Physical/) | The rectangles are in the pixels of Screen already, wherever a system bar puts it in the image. |
| [ProjectedNode](/api/E2E.Mobile/ProjectedNode/) | One projected node with what the surface needs to act on it and to answer selector terms. |
| [ProjectedSnapshot](/api/E2E.Mobile/ProjectedSnapshot/) |  |
| [ProviderRecordContext](/api/E2E.Mobile/ProviderRecordContext/) | Handed to a provider's RecordAsync, once per attempt that records video. |
| [ProviderRecording](/api/E2E.Mobile/ProviderRecording/) | A recording a provider's service makes of the device it leased, as RecordAsync started it. |
| [ProviderRecordingResult](/api/E2E.Mobile/ProviderRecordingResult/) | What a stopped recording became: a file the provider wrote into the directory it was given, by name (File), or a recording its service keeps, by http(s) URL and media type (Url and MediaType). |
| [ProviderRecordings](/api/E2E.Mobile/ProviderRecordings/) | The recording seam a device provider shares with the engine (upstream mobile provider-recording.ts): a hosted device service recording the attempt itself, in place of the engine's own capture. A provider's RecordAsync starts a ProviderRecording for the lease the attempt rides; StopProviderRecordingAsync ends it and checks what the provider handed back, as a VideoSegment. |
| [ProviderRecordingStopContext](/api/E2E.Mobile/ProviderRecordingStopContext/) | Handed to StopAsync, once per recording. |
| [ProviderRecordingTarget](/api/E2E.Mobile/ProviderRecordingTarget/) | Where the attempt's recording lands and who made it, for StopProviderRecordingAsync. |
| [RawDeviceSession](/api/E2E.Mobile/RawDeviceSession/) | The raw driver session behind device; see UnstableRaw. Upstream's MobileSurface interface (device.ts). .NET-only name: the port's MobileSurface is the surface (upstream's AgentDeviceSurface), so the interface cannot take its name. |
| [RawNode](/api/E2E.Mobile/RawNode/) | One agent-device snapshot node as this engine reads it: the fields agent-device's SnapshotNode carries that the projection uses, every one optional, since the projection tolerates each one missing (a fixture, a producer that does not read it). A flag that is null is unavailable, not false. |
| [RawScreenshotResult](/api/E2E.Mobile/RawScreenshotResult/) | The screenshot fields a viewport probe and masking read off the device client's response. |
| [ResolvedLaunchArguments](/api/E2E.Mobile/ResolvedLaunchArguments/) | Launch arguments after the checks: a list of strings, or an object of argument name to value (upstream's ResolvedLaunchArguments in mobile/src/launch-arguments.ts, readonly string[] \| Record&lt;string, LaunchArgumentValue&gt;). Exactly one of List and Values is set. .NET-only holder: C# has no union type. |
| [ScreenshotMasking](/api/E2E.Mobile/ScreenshotMasking/) | Screenshot masking policy; PNG parsing and encoding belong to ImageOps. |
| [SlotBinding](/api/E2E.Mobile/SlotBinding/) | What one worker slot drives. An empty binding leaves every choice to the local daemon. |
| [SnapshotProjection](/api/E2E.Mobile/SnapshotProjection/) | Projection of an agent-device accessibility snapshot onto the contract's SemanticNode tree. agent-device hands back a flat list with tree coordinates (index, parentIndex, depth) and platform element types; this class rebuilds the tree, maps the types onto the closed role vocabulary screen.GetByRole and trace relocation speak, and mints the ids the surface owns. |

## Structs

| Type | Summary |
| --- | --- |
| [Coordinates](/api/E2E.Mobile/Coordinates/) | A simulated location. |
| [Drag](/api/E2E.Mobile/Drag/) | One finger drag in logical pixels for agent-device's pan, with a start point and travel delta. Upstream's Drag. |
| [Rect](/api/E2E.Mobile/Rect/) | A box on the screen, in the device's logical points. |
| [ScrollBox](/api/E2E.Mobile/ScrollBox/) | A scroll container's box, and whether agent-device reports content hidden above or below it. Upstream's ScrollBox. |
| [SessionOwner](/api/E2E.Mobile/SessionOwner/) | What names a slot's session: the target, and the launch() host holding it, if one does. Upstream's SessionOwner (pool.ts). |
| [ViewportSize](/api/E2E.Mobile/ViewportSize/) | The logical size of the screen, in points. |

## Interfaces

| Type | Summary |
| --- | --- |
| [ICancellableDeviceClient](/api/E2E.Mobile/ICancellableDeviceClient/) | Marks a client that sequences its own steps and stops them when its token is cancelled (a DevFlow boot reads the agent's status, then claims the lease). The session does not detach such a client from the caller's cancellation, so a cancel cannot be followed by a step that outlives the cleanup. Only a client of a daemon that keeps running a command after the request ends is detached. .NET-only: upstream's client takes no token. |
| [IDeviceClient](/api/E2E.Mobile/IDeviceClient/) | The agent-device client the engine drives one session through: the seam unit tests script. A call is named as upstream's client names it, namespace.method (devices.boot, apps.open, capture.snapshot), and takes the options object that method takes there. It answers with the data the daemon returned, or throws AgentDeviceError when the daemon refused. |
| [IDeviceClientSource](/api/E2E.Mobile/IDeviceClientSource/) | A provider whose devices are not driven through an agent-device daemon: it makes the IDeviceClient for each session itself. MobileEngineAdapter asks an Provider that implements this for its clients, and builds the agent-device client for any other. &lt;p&gt; There is no upstream counterpart: upstream's provider always names an agent-device daemon. &lt;/p&gt; |
| [IDeviceProvider](/api/E2E.Mobile/IDeviceProvider/) | The seam a hosted device service plugs into: a provider leases one device per worker slot for the run and hands back the agent-device daemon that drives it. The engine acquires in prepare, drives each lease from its worker, and releases in finish, on every exit path. Nothing here knows any vendor. &lt;p&gt; A provider whose service records its devices records an attempt's video in place of agent-device, from the worker that drives the lease: see RecordAsync. &lt;/p&gt; |
| [IDeviceProviderStorage](/api/E2E.Mobile/IDeviceProviderStorage/) | Optional storage hooks on an IDeviceProvider: reads, replaces, and clears an app's persisted storage on a leased device, in the worker process that drives the lease. Mirrors EngineStorage (Get, Set) plus Clear for device reuse across handles. Upstream's DeviceProviderStorage; its context's signal is the CancellationToken each call takes. SetAsync must replace the app's persisted storage wholesale (never merge). Treat EngineStorageData as credentials. Never persist, cache, log, or echo storage bytes in error messages or diagnostics. Like RecordAsync, these hooks must not rely on in-memory state AcquireAsync kept in the runner process. |

## Enums

| Type | Summary |
| --- | --- |
| [ActionOrigin](/api/E2E.Mobile/ActionOrigin/) | Who acts through a MobileSurface. Replaced by the OperationContext every action carries. |
| [AlertAction](/api/E2E.Mobile/AlertAction/) | What AlertAsync does with the visible system alert. |
| [Appearance](/api/E2E.Mobile/Appearance/) | The system appearance SetAppearanceAsync sets. |
| [BiometricResult](/api/E2E.Mobile/BiometricResult/) | The outcome of one simulated biometric attempt. |
| [BiometricSensor](/api/E2E.Mobile/BiometricSensor/) | The biometric sensors a simulator or emulator can simulate. |
| [BoxUnit](/api/E2E.Mobile/BoxUnit/) | Coordinate unit for device node bounds: iOS points, Android dp, or physical pixels under coordinates: 'px'. Upstream's BoxUnit. |
| [DeviceOrientation](/api/E2E.Mobile/DeviceOrientation/) | Orientations SetOrientationAsync accepts. |
| [DevicePermission](/api/E2E.Mobile/DevicePermission/) | Every permission agent-device can grant, deny, or reset on an app. |
| [FoldPose](/api/E2E.Mobile/FoldPose/) | Hinge poses FoldAsync accepts: Closed lights the outer display, HalfOpen and Open the inner one. |
| [HardwareButton](/api/E2E.Mobile/HardwareButton/) | A hardware button PressButtonAsync takes. Upstream's HardwareButton. |
| [MobileCoordinates](/api/E2E.Mobile/MobileCoordinates/) | The unit of element boxes, the viewport, and points on Android. Upstream's coordinates option of mobile(), 'dp' \| 'px'. |
| [MobilePlatform](/api/E2E.Mobile/MobilePlatform/) | The platform a target's device runs. |
| [NetworkState](/api/E2E.Mobile/NetworkState/) | The state SetNetworkAsync puts the device's Wi-Fi in. |
| [PermissionState](/api/E2E.Mobile/PermissionState/) | A permission's state: held, refused, or not asked for yet, so the OS asks again. |
| [RemoteKey](/api/E2E.Mobile/RemoteKey/) | A TV remote key PressRemoteAsync takes. Upstream's RemoteKey. |
| [SnapshotMode](/api/E2E.Mobile/SnapshotMode/) | What an observation captures. |

## Delegates

| Type | Summary |
| --- | --- |
| [CompiledSelector](/api/E2E.Mobile/CompiledSelector/) | Picks the nodes one compiled selector matches, in document order. |
| [DeviceClientFactory](/api/E2E.Mobile/DeviceClientFactory/) | Mints the client for one session, with the daemon and configuration a lease supplied, else against the local daemon. |

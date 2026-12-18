---
title: "E2E.Engine"
description: "Public types in the `E2E.Engine` namespace."
editUrl: false
sidebar:
  label: "E2E.Engine"
---

[API reference](/api/)

Public types in the `E2E.Engine` namespace.

## Classes

| Type | Summary |
| --- | --- |
| [AppEvent](/api/E2E.Engine/AppEvent/) | What the app did on its own, as the session passes it on: a log line, or where it went. |
| [AppLogEntry](/api/E2E.Engine/AppLogEntry/) | One line of what the app did on its own, as an engine reports it to AppLog (upstream's AppLogEntry): console output, an exception nothing caught, a failed request. The harness redacts and bounds it. |
| [AppLogEvent](/api/E2E.Engine/AppLogEvent/) | An app log entry the engine reported. |
| [AppLogRequest](/api/E2E.Engine/AppLogRequest/) | A request that failed or got an error status: the fields of upstream's network engine event. |
| [AppLogRoute](/api/E2E.Engine/AppLogRoute/) | Upstream's AppLogRoute (engine/session.ts): where the engine's app log goes. The engine reports from startAttempt on, before any step records; what arrives before a sink is set waits, up to a bound per kind, and each kind has its own quota so chatter never crowds out an error. |
| [AppNavigationEvent](/api/E2E.Engine/AppNavigationEvent/) | A line saying where the app went (upstream's navigated). |
| [Blob](/api/E2E.Engine/Blob/) | Binary data an engine hands over with a media type and no file path: the .NET equivalent of the Blob upstream's engine contract uses for screenshots, video segments, and saved state. Backed by bytes in memory, or by a file the harness streams without reading it whole (upstream's openAsBlob); an engine keeps such a file until its handle is disposed. |
| [BoundingBox](/api/E2E.Engine/BoundingBox/) | A viewport-relative rectangle in CSS pixels. |
| [BrowserClockInstallOptions](/api/E2E.Engine/BrowserClockInstallOptions/) | The options of Browser.Clock.InstallAsync. |
| [BrowserCookie](/api/E2E.Engine/BrowserCookie/) | A browser cookie. When setting one, give either Url, or Domain with an optional Path, never both. |
| [BrowserDownload](/api/E2E.Engine/BrowserDownload/) | A download the browser saved: the test's own file, kept until the test's context closes (upstream's waitForDownload result, { path, suggestedFilename }). The report keeps a redacted copy as a download artifact. |
| [BrowserDownloadContext](/api/E2E.Engine/BrowserDownloadContext/) | Handed to ReadAsync, once per file. |
| [BrowserLease](/api/E2E.Engine/BrowserLease/) | One leased browser, as AcquireAsync returns it and ReleaseAsync gets it back. A provider may derive from it and keep further fields: release gets that same object, while only the declared fields travel from the runner to the worker that attaches to it. |
| [BrowserProviderDownloads](/api/E2E.Engine/BrowserProviderDownloads/) | How a download reaches the runner from a browser on another machine. The browser saves every file to its own disk, where the runner cannot open it, so the engine points the browser's downloads at Dir there and reads each finished file back through ReadAsync. |
| [BrowserReleaseContext](/api/E2E.Engine/BrowserReleaseContext/) | Handed to release, once per lease. |
| [BrowserRequest](/api/E2E.Engine/BrowserRequest/) | What the engine asks a provider for: one browser for one worker slot, or for one attempt, of a run. |
| [BrowserResponse](/api/E2E.Engine/BrowserResponse/) | A response an engine observed, with its body still being read. |
| [CallBudget](/api/E2E.Engine/CallBudget/) | One engine call's budget: its deadline, the check every input passes, and whether any input went out, which decides how a failure is reported. Upstream's CallBudget (engine/timing.ts); the engines' budgets derive from it with their own failure translation. |
| [CdpTarget](/api/E2E.Engine/CdpTarget/) | A CDP connection endpoint and its handshake headers, resolved together (upstream CdpTarget). A bare endpoint converts implicitly. |
| [CookieFilter](/api/E2E.Engine/CookieFilter/) | Cookie filters are combined; a string matches the field exactly, a regular expression matches its text. |
| [CustomLocatorOptions](/api/E2E.Engine/CustomLocatorOptions/) | What CustomLocator takes beside the screen and the query. Upstream's CustomLocatorOptions. |
| [Dialog](/api/E2E.Engine/Dialog/) | A native dialog as a test's handler sees it (upstream's Dialog). |
| [DialogHandler](/api/E2E.Engine/DialogHandler/) | What answers a native dialog (upstream's DialogHandler): Accept, Dismiss, or a function that must call AcceptAsync(string) or DismissAsync() before it returns. |
| [DocumentElement](/api/E2E.Engine/DocumentElement/) | A mutable control on a DocumentPage. |
| [DocumentEngine](/api/E2E.Engine/DocumentEngine/) | In-memory page engine for samples and tests that do not need a browser: a handle factory built by DefineEngine(EngineSpec), its hooks delegating to the session one attempt at a time holds over a DocumentWorld. Each open builds a fresh page from the route mapped on the world. Actions mutate that page until the next open. app.back rebuilds the previous route, app.restart drops the history and context.storage.clear blanks the document, which the next open builds again. The document engine has no browser, so the Browser fixture is unsupported. .NET-only holder name: C# has no free functions, and a method cannot take the name of its namespace. |
| [DocumentPage](/api/E2E.Engine/DocumentPage/) | One in-memory screen. Builder methods append controls in reading order. |
| [DocumentWorld](/api/E2E.Engine/DocumentWorld/) | Routes a DocumentEngine can open. Each open builds a new page from the mapped factory. |
| [Engine&lt;TWorkerData&gt;](/api/E2E.Engine/Engine-1/) | The body of one target under contract v2 (upstream's Engine, engine/index.ts): static facts, run setup, and an optional Start. What a target can do is graded from the handle Open returns. |
| [EngineActionKinds](/api/E2E.Engine/EngineActionKinds/) | The action kinds of the engine contract, by upstream's names, in contract order: what an engine declares in ActionKinds and PointerActionKinds. Upstream's LOCATOR_ACTION_KINDS and POINTER_ACTION_KINDS. |
| [EngineActions](/api/E2E.Engine/EngineActions/) | What EngineActions says Perform honors (upstream's EngineActions). |
| [EngineAppDeclaration](/api/E2E.Engine/EngineAppDeclaration/) | The app a target declares, as its engine reads it at config load (upstream's EngineAppDeclaration): the target's app, with the URL the target opens. The harness has checked the shape of every field before Validate sees it. |
| [EngineAppInfo](/api/E2E.Engine/EngineAppInfo/) | The app the harness resolved from the target's declaration, as an engine reads it: its base URL, origin, and site policy, and what a device launches. Upstream's EngineApp (the port's EngineAppInfo before it, kept for the doctor hook), with the members the port's config declares. |
| [EngineArtifacts](/api/E2E.Engine/EngineArtifacts/) | Upstream's EngineArtifacts: screenshots and videos. |
| [EngineArtifactsSpec](/api/E2E.Engine/EngineArtifactsSpec/) | Upstream's artifacts hooks of an engine: the screenshot, and video started and stopped together. |
| [EngineAttemptContext](/api/E2E.Engine/EngineAttemptContext/) | Upstream's EngineAttemptContext (engine/index.ts): what an engine's StartAttempt is given once per attempt, with the callbacks that carry what the engine learns back to the harness. Over the engine protocol each callback is a message to the client. |
| [EngineBasicAuth](/api/E2E.Engine/EngineBasicAuth/) | HTTP Basic credentials for the app's origin, as a target declares them on its app (upstream's EngineBasicAuth). |
| [EngineCall](/api/E2E.Engine/EngineCall/) | What an engine call carries about the call itself, as the contract-v2 handle takes it last (upstream's EngineCall, engine/contract.ts). Where upstream's call has signal and timeoutMs, this one has Signal and Timeout; the Signal also cancels when the budget runs out. |
| [EngineCleanupContext](/api/E2E.Engine/EngineCleanupContext/) | Upstream's EngineCleanupContext: the signal and the cleanup budget the harness hands an engine's cleanup hooks. |
| [EngineDisposeContext](/api/E2E.Engine/EngineDisposeContext/) | What DisposeAsync is given: the cleanup budget of one engine's dispose, and whether it may keep what it holds for a replacement worker. Upstream's EngineDisposeContext (engine/index.ts). |
| [EngineDisposeOptions](/api/E2E.Engine/EngineDisposeOptions/) | Handed to every dispose of the contract (upstream's EngineDisposeOptions, engine/index.ts). |
| [EngineDoctorCheck](/api/E2E.Engine/EngineDoctorCheck/) | One finding of DoctorAsync. Upstream's EngineDoctorCheck. |
| [EngineDoctorInfo](/api/E2E.Engine/EngineDoctorInfo/) | The facts handed to an engine's doctor (DoctorAsync), once per target in the process e2e doctor runs in. Upstream's EngineDoctorInfo; its signal is the CancellationToken of the call. |
| [EngineDownload](/api/E2E.Engine/EngineDownload/) | A download the engine reports to the attempt's report (upstream's { type: 'download', data, suggestedFilename } event). .NET-only shape: Path names the engine's own copy, which stays readable until the engine's attempt ends, where upstream's data is a Blob over it. |
| [EngineEvent](/api/E2E.Engine/EngineEvent/) | One thing the app or the engine did on its own, reported through OnEvent: a notice, a console line, a page error, a failed request, a system line, a navigation, a download, a trace snapshot, or a failure no step awaited. Upstream's EngineEvent (engine/index.ts). |
| [EngineEvent.Console](/api/E2E.Engine/EngineEvent.Console/) | A line of the app's console. Upstream's { type: 'console' }. |
| [EngineEvent.Download](/api/E2E.Engine/EngineEvent.Download/) | A file the app downloaded. Core writes it into the attempt's folder, a text file redacted first. Keep a file-backed blob (see OpenAsBlob) until the handle is disposed. Upstream's { type: 'download' }. |
| [EngineEvent.Failure](/api/E2E.Engine/EngineEvent.Failure/) | A failure on a path no step awaited (a throwing route or dialog handler, an unhandled native dialog). The attempt fails with the first one, as a step would; an error already classified keeps its code. Upstream's { type: 'error' }. |
| [EngineEvent.Navigation](/api/E2E.Engine/EngineEvent.Navigation/) | Where the app went on its own, as one line: navigated to /login. Upstream's { type: 'navigation' }. |
| [EngineEvent.Network](/api/E2E.Engine/EngineEvent.Network/) | A request: failed, or answered with an error status. Upstream's { type: 'network' }. |
| [EngineEvent.Notice](/api/E2E.Engine/EngineEvent.Notice/) | One line of progress, the one event doctor, prepare and start report. Upstream's EngineNoticeEvent. |
| [EngineEvent.PageError](/api/E2E.Engine/EngineEvent.PageError/) | An error nothing in the app caught. Upstream's { type: 'pageError' }. |
| [EngineEvent.Snapshot](/api/E2E.Engine/EngineEvent.Snapshot/) | A screen for the trace: what a locate matched against, or one read right after an action. Never an observation: its refs are not valid for Perform. Only emitted when Traced was set. Upstream's { type: 'snapshot' }. |
| [EngineEvent.System](/api/E2E.Engine/EngineEvent.System/) | The system the app runs on: a crash, an OS log. Upstream's { type: 'system' }. |
| [EngineExtend](/api/E2E.Engine/EngineExtend/) | Helpers an engine's Extend builds its members with: none needs a handle or an attempt, since each reads what it needs off the screen it is given. Upstream's engine/extend.ts. .NET-only holder name: C# has no free functions. |
| [EngineExtension](/api/E2E.Engine/EngineExtension/) | What Extend returns (upstream's EngineExtension, engine/index.ts): the platform-specific test APIs and agent tools an engine builds over its handle. .NET-only shape: the members TypeScript copies flat onto context and the facts context.metadata reads are objects the harness reads as context.Members&lt;T&gt;() and context.Metadata&lt;T&gt;(). |
| [EngineFinishInfo](/api/E2E.Engine/EngineFinishInfo/) | The facts handed to an engine's finish (FinishAsync), once per run and target after the last worker is gone, with the cleanup budget of one hook. Upstream's EngineFinishInfo. |
| [EngineFixtureContext](/api/E2E.Engine/EngineFixtureContext/) | What an engine's fixture gets from the attempt, once per attempt. Upstream's EngineFixtureContext, of which the port has locator only: its fixtures take their own cancellation tokens, and record their steps through RunOperationAsync. |
| [EngineHandle](/api/E2E.Engine/EngineHandle/) | Upstream's engine handle (defineEngine's result, engine/manifest.ts): the validated engine with its capability set. A handle is only built by DefineEngine(EngineSpec). |
| [EngineHandleAdapter](/api/E2E.Engine/EngineHandleAdapter/) | .NET-only (#2410): expresses an in-tree IEngine as an EngineHandle, so CreateEngineSession(EngineSessionOptions) has an input before #2341 defines the engines as handles. Upstream's engines are handles; this adapter is removed with IEngine. The handle serves one attempt at a time, as one worker does. The pointer actions and the keyboard dismissal an IEngineSession declares per session are declared on the IEngine up front (PointerActionKinds, CanDismissKeyboard), as a handle declares them. Each node an observation or a locate returns is minted a NodeRef whose id is the engine's own Ref, and the adapter keeps the nodes by id so a Perform on a ref reaches the engine with the node it minted. A locator an engine does not resolve itself is resolved over its observation, so every handle has Locate, as upstream's engines do. |
| [EngineHandleBridge](/api/E2E.Engine/EngineHandleBridge/) | .NET-only, temporary (#3459): expresses an EngineHandle, which DefineEngine(EngineSpec) built over an IEngine, as the EngineSessionHandle contract v2 opens (upstream's EngineWorker.open, engine/index.ts), so core can open an in-tree engine the way it opens a v2 engine while the engines move to Engine&lt;T&gt; one per PR. It is removed with IEngine and EngineHandle. Every member maps one to one; the differences are named where they are bridged: &lt;ul&gt;&lt;li&gt;One EngineCall replaces the OperationContext: its ScreenId is the context's Screen.&lt;/li&gt;&lt;li&gt;Navigate is the engine's Open, or its OpenLink when it opens no URL (a device engine). An engine with a restart and no Open launches a pinned app (upstream's launchesPinnedApp): its restart is also OpenApp, so a handle with an OpenApp is a pinned app and one with Navigate beside it opens links.&lt;/li&gt;&lt;li&gt;Flush settles the attempt and Dispose ends it, as SettleAttempt and EndAttempt do.&lt;/li&gt;&lt;li&gt;Storage is the engine's State; the viewport intersection, keyboard, screens and artifacts keep their shape.&lt;/li&gt;&lt;li&gt;SwitchTab and CloseTab take a tab index, which contract v2 does not have: its screens are addressed by id (EngineScreens). An engine that declares them is read as Focus and Close, so the handle declares them through its screens.&lt;/li&gt;&lt;/ul&gt; |
| [EngineInitInfo](/api/E2E.Engine/EngineInitInfo/) | What a worker's init is given, once per worker, before its first attempt. Upstream's EngineInitInfo. |
| [EngineIsolation](/api/E2E.Engine/EngineIsolation/) | Upstream's EngineIsolation (engine/index.ts): how long the state behind an engine's fixtures, app, and screen lives. |
| [EngineKeyboard](/api/E2E.Engine/EngineKeyboard/) | Upstream's EngineKeyboard. Requires Observe: input to whatever holds focus. |
| [EngineKeyboardSpec](/api/E2E.Engine/EngineKeyboardSpec/) | Upstream's keyboard hooks of an engine (engine/index.ts): typing, pressing, and dismissing. |
| [EngineManifest](/api/E2E.Engine/EngineManifest/) | Upstream's defineEngine and isEngineHandle (engine/manifest.ts). The engine manifest: DefineEngine(EngineSpec) validates an engine at config load, synchronously and loudly, and computes its capability set. A combination the contract does not allow is INVALID_CONFIG, never a silent demotion to a lower tier. .NET-only holder name: C# has no free functions. |
| [EngineMembersSpec](/api/E2E.Engine/EngineMembersSpec/) | What an engine adds to the core context and to each screen, instead of a fixture of its own: url and goto on a browser's screens. Upstream's Engine.members. |
| [EngineNavigateOptions](/api/E2E.Engine/EngineNavigateOptions/) | Upstream's EngineNavigateOptions: the URL as the test or the agent wrote it. |
| [EngineOpenOptions](/api/E2E.Engine/EngineOpenOptions/) | Handed to Open (upstream's EngineOpenOptions). |
| [EnginePointerActions](/api/E2E.Engine/EnginePointerActions/) | What PerformAt honors (upstream's EnginePointerActions). |
| [EnginePrepareInfo](/api/E2E.Engine/EnginePrepareInfo/) | The facts handed to an engine's prepare (PrepareAsync), once per run and target in the runner process, before any worker exists. Upstream's EnginePrepareInfo. |
| [EnginePrepareOptions](/api/E2E.Engine/EnginePrepareOptions/) | Handed to Prepare, once per run and target in the orchestrator process (upstream's EnginePrepareOptions). |
| [EnginePrepareResult](/api/E2E.Engine/EnginePrepareResult/) | What prepare learned that the run must honour. Upstream's EnginePrepareResult. |
| [EnginePrepareResult&lt;TWorkerData&gt;](/api/E2E.Engine/EnginePrepareResult-1/) | What Prepare provisioned (upstream's EnginePrepareResult). |
| [EnginePressOptions](/api/E2E.Engine/EnginePressOptions/) | Upstream's EnginePressOptions. |
| [EngineResults](/api/E2E.Engine/EngineResults/) | Upstream's engine/results.ts (handleShapeProblem): what an engine returns, held to the contract at the seam, so a wrong shape fails where the engine produced it, not as a missing member later. .NET-only holder name: C# has no free functions. |
| [EngineScreen](/api/E2E.Engine/EngineScreen/) | One open screen of a session: a tab, or a window. Upstream's EngineScreen (engine/index.ts). |
| [EngineScreens](/api/E2E.Engine/EngineScreens/) | Upstream's EngineScreens. Requires Observe: the screens of a handle, each addressable. An engine that declares it honors ScreenId on every call that reads or acts on a screen. |
| [EngineScreenshot](/api/E2E.Engine/EngineScreenshot/) | A captured viewport: PNG bytes, and how many image pixels one viewport (CSS) pixel takes. |
| [EngineScreenshotOptions](/api/E2E.Engine/EngineScreenshotOptions/) | What ScreenshotArtifactAsync captures when it is not the viewport. Upstream's EngineScreenshotOptions. |
| [EngineScreensSpec](/api/E2E.Engine/EngineScreensSpec/) | capability: screens - requires observation. The screens of a session, each addressable on its own: an engine that declares it honors Screen on every call that reads or acts on a screen, without making that screen the active one. Every id parameter takes FirstScreen too. An id that names no open screen is ACTION_FAILED. Upstream's EngineScreens. |
| [EngineScreenTarget](/api/E2E.Engine/EngineScreenTarget/) | Upstream's EngineScreenTarget: names one screen. |
| [EngineSessionFactory](/api/E2E.Engine/EngineSessionFactory/) | Upstream's createEngineSession (engine/session.ts): the engine-to-session adapter. One adapter per attempt satisfies ITargetSession over the engine contract, and is the single seam every engine call crosses. A capability the engine does not declare fails loud with UNSUPPORTED_CAPABILITY at the moment of use, a press key outside the grammar fails with INVALID_ARGUMENT before any engine sees it, and anything an engine throws that is not an EngineException is normalized to a non-retryable ENGINE_FAILURE. .NET-only holder name: C# has no free functions, and EngineSessions is the worker class of run/engine-sessions.ts. |
| [EngineSessionHandle](/api/E2E.Engine/EngineSessionHandle/) | One isolated handle Open returns, and every operation on it (upstream's EngineSessionHandle, engine/index.ts). What it declares is what the target can do while it is open: a member it leaves out fails with UNSUPPORTED_CAPABILITY when a test reaches for it. Every operation takes its EngineCall last. .NET-only shape: an optional TypeScript method is a nullable delegate property, so a handle that declares half a capability is representable and HandleShapeProblem(EngineSessionHandle) reports it. |
| [EngineSessionOptions](/api/E2E.Engine/EngineSessionOptions/) | Upstream's createEngineSession options (engine/session.ts). |
| [EngineSessionSpec](/api/E2E.Engine/EngineSessionSpec/) | Upstream's session hooks of an engine: opening, navigating back, resizing, switching and closing tabs, restarting, and resetting the app. |
| [EngineSnapshot](/api/E2E.Engine/EngineSnapshot/) | Upstream's EngineSnapshot (engine/index.ts): what an engine's observe returns. A snapshot with TreeUnavailable carries only the root reference and the pixels. |
| [EngineSpec](/api/E2E.Engine/EngineSpec/) | Upstream's Engine (engine/index.ts): what an engine author declares, handed to DefineEngine(EngineSpec). Every member is optional; DefineEngine(EngineSpec) validates the combination and computes the capability set. |
| [EngineStartOptions](/api/E2E.Engine/EngineStartOptions/) | Passed to StartAsync once per test attempt. |
| [EngineStartOptions&lt;TWorkerData&gt;](/api/E2E.Engine/EngineStartOptions-1/) | Handed to Start, once per worker or host (upstream's EngineStartOptions). |
| [EngineStateSpec](/api/E2E.Engine/EngineStateSpec/) | Upstream's state hooks of an engine: capturing and restoring the app's state. |
| [EngineStepBudget](/api/E2E.Engine/EngineStepBudget/) | A step's budget (upstream's EngineStepBudget, engine/index.ts): the harness's action, assertion, or test timeout, a number of milliseconds, or none when the step owns its deadline. .NET-only shape: TypeScript writes the union inline. |
| [EngineStepBudget.FixedBudget](/api/E2E.Engine/EngineStepBudget.FixedBudget/) | A fixed time. |
| [EngineStepBudget.HarnessBudget](/api/E2E.Engine/EngineStepBudget.HarnessBudget/) | One of the harness's budgets, by name. |
| [EngineStepFactory](/api/E2E.Engine/EngineStepFactory/) | The step builder Extend and Screen receive, bound to one handle (and screen). The function it returns records one step per call, resolves its budget, and passes run the EngineCall first. Upstream's EngineStepFactory. .NET-only shape: an overload per argument count, since C# has no variadic generics. |
| [EngineStepOptions](/api/E2E.Engine/EngineStepOptions/) | How one step EngineStepFactory builds is recorded and budgeted (upstream's EngineStepOptions). .NET-only shape: the callbacks take the step's arguments as an array, since C# has no variadic generics. |
| [EngineStepViewport](/api/E2E.Engine/EngineStepViewport/) | What a successful step records as its viewport: positive integer dimensions and a finite positive scale. |
| [EngineStorage](/api/E2E.Engine/EngineStorage/) | Upstream's EngineStorage: persisted app or browser storage. It is a credential: the harness encrypts it at rest and never logs, reports, or sends it to a model. An engine must not persist, cache, or log it, or echo it in an error. |
| [EngineTabs](/api/E2E.Engine/EngineTabs/) | Upstream's EngineTabs (engine/index.ts): the tabs a surface has open, as a snapshot reports them. |
| [EngineTypeOptions](/api/E2E.Engine/EngineTypeOptions/) | Upstream's EngineTypeOptions. |
| [EngineValidateOptions](/api/E2E.Engine/EngineValidateOptions/) | Handed to Validate beside the declaration. Upstream's EngineValidateOptions. |
| [EngineValidateResult](/api/E2E.Engine/EngineValidateResult/) | What Validate may return. Upstream's EngineValidateResult. |
| [EngineWorker](/api/E2E.Engine/EngineWorker/) | One worker or host scope, as Start returns it (upstream's EngineWorker). |
| [EnvironmentFacts](/api/E2E.Engine/EnvironmentFacts/) | Upstream's EnvironmentFacts (engine/session.ts): what the engine said the attempt runs on, bounded to eight facts, with each name and value redacted before it is clipped. |
| [ExpressionResolution](/api/E2E.Engine/ExpressionResolution/) | The reference locator semantics over a semantic tree, as upstream's resolveExpression in engine/resolve.ts. An engine over such a tree (a device's accessibility snapshot, an in-memory fake) calls this instead of interpreting the expression itself; an engine with a native query engine (a browser) reproduces these rules. One immediate pass, every match in document order; polling, strictness, and staleness stay with the runner. .NET-only holder name: C# has no free functions. |
| [KeyGrammar](/api/E2E.Engine/KeyGrammar/) | .NET-only holder name (C# has no free functions): upstream's KEY_MODIFIERS, KEY_NAMES and parseKey in engine/contract.ts. The key grammar of press, shared by every engine so a test's key names are portable: zero or more modifiers and one key, joined by +. A modifier is Shift, Control, Alt, Meta, or ControlOrMeta. A named key is one of KeyNames. Any single printable character is typed as itself. The harness refuses a key outside it with INVALID_ARGUMENT (Keys.RequireKey); an engine without a grammar-valid key refuses it with UNSUPPORTED_CAPABILITY. It never reinterprets the spelling. |
| [LocatorAction](/api/E2E.Engine/LocatorAction/) | A deterministic action PerformAsync carries out on one node. |
| [LocatorAction.Blur](/api/E2E.Engine/LocatorAction.Blur/) | Removes focus from the node if it is focused. Web only: a device engine does not declare it. |
| [LocatorAction.Check](/api/E2E.Engine/LocatorAction.Check/) |  |
| [LocatorAction.Clear](/api/E2E.Engine/LocatorAction.Clear/) |  |
| [LocatorAction.DoubleTap](/api/E2E.Engine/LocatorAction.DoubleTap/) | A double tap. Modifiers are held for both clicks, as for LocatorAction.Tap. |
| [LocatorAction.DragTo](/api/E2E.Engine/LocatorAction.DragTo/) | Drags the node onto Target, a ref of the observation or locate that named the node. |
| [LocatorAction.Fill](/api/E2E.Engine/LocatorAction.Fill/) |  |
| [LocatorAction.Focus](/api/E2E.Engine/LocatorAction.Focus/) |  |
| [LocatorAction.Hover](/api/E2E.Engine/LocatorAction.Hover/) | Moves the pointer over the node. |
| [LocatorAction.LongPress](/api/E2E.Engine/LocatorAction.LongPress/) | A press held on the node for Duration, or for the engine's own default hold when it is null. |
| [LocatorAction.MultiTap](/api/E2E.Engine/LocatorAction.MultiTap/) | Count taps in a row on one point: 3 or more, since 2 is LocatorAction.DoubleTap. A browser reads them as one multi-click (a triple click selects a paragraph); a device presses them at its own cadence, which a gesture detector may not read as one. Not a kind of SPI v1, so an engine lists it explicitly. Modifiers are held for every click, as for LocatorAction.Tap. Upstream's multiTap. |
| [LocatorAction.Press](/api/E2E.Engine/LocatorAction.Press/) |  |
| [LocatorAction.ScrollIntoView](/api/E2E.Engine/LocatorAction.ScrollIntoView/) | Scrolls the node's nearest scrollable container until the node is in the viewport. |
| [LocatorAction.ScrollTo](/api/E2E.Engine/LocatorAction.ScrollTo/) | Scrolls a container to one of its edges, as far as it goes. On a node: the node when it scrolls along the edge's axis, else its nearest ancestor that does; an engine that cannot tell which node scrolls drags inside the node's own box. On the observation root: the screen's main scrolling content, else what is under the viewport's center. The engine resolves once the container cannot scroll further toward Edge, at once when it is there already or nothing scrolls along that axis, and stops when the operation's budget runs out. Not a kind of SPI v1, so an engine lists it explicitly. Upstream's scrollTo. |
| [LocatorAction.SecondaryTap](/api/E2E.Engine/LocatorAction.SecondaryTap/) | A right click, or the platform's equivalent. Modifiers are held for the click, as for LocatorAction.Tap. |
| [LocatorAction.Select](/api/E2E.Engine/LocatorAction.Select/) | Selects one option: the one whose value or label is Text, or the one Option names by its label, its value, or its index. Exactly one of the two is set. |
| [LocatorAction.SetInputFilePayloads](/api/E2E.Engine/LocatorAction.SetInputFilePayloads/) | Sets the files of a file input, or of a control that opens a file chooser, from memory. An empty Files clears the input. Upstream's setInputFilePayloads; only an engine that declares that kind receives it. |
| [LocatorAction.SetInputFiles](/api/E2E.Engine/LocatorAction.SetInputFiles/) | Sets the files of a file input, or of a control that opens a file chooser when clicked, such as a button over a hidden input. Paths are absolute: the locator resolves them from the project root. |
| [LocatorAction.Swipe](/api/E2E.Engine/LocatorAction.Swipe/) | Scrolls a scrollable node about three quarters of its height or width. The viewport swipe is SwipeAsync. Continuation marks a further viewport swipe in the same Screen.ScrollUntilVisibleAsync search, after a fresh check of the target: an engine can use it to shorten the wait between swipes. The first swipe, standalone swipes, and agent replay leave it false (upstream's continuation?: true). |
| [LocatorAction.Tap](/api/E2E.Engine/LocatorAction.Tap/) | A tap. Modifiers are held for the click, and only an engine that declares TapModifiers receives them. |
| [LocatorAction.Uncheck](/api/E2E.Engine/LocatorAction.Uncheck/) |  |
| [NodeRef](/api/E2E.Engine/NodeRef/) | Upstream's NodeRef (engine/contract.ts): a node's stable id and the revision of the observation or resolution that minted it. |
| [NodeStates](/api/E2E.Engine/NodeStates/) | Boolean states a platform can report for one node. |
| [Observation](/api/E2E.Engine/Observation/) | A redacted semantic snapshot of the current screen. |
| [ObservationLimits](/api/E2E.Engine/ObservationLimits/) | Limits from the engine contract. Engines cut names and text before they reach the model. |
| [ObservationPixels](/api/E2E.Engine/ObservationPixels/) | Upstream's ObservationPixels: an encoded image of the screen with every secure field covered, and its geometry. Named apart from the port's EngineScreenshot, which carries no geometry. |
| [ObservationRedaction](/api/E2E.Engine/ObservationRedaction/) | Upstream's Observation.redaction: the counts the session judges a capture's pixels by; fewer masked regions than secure nodes withholds the pixels and keeps the tree. |
| [ObserveOptions](/api/E2E.Engine/ObserveOptions/) | What an observation takes besides the tree. Upstream's EngineObserveOptions. |
| [OperationContext](/api/E2E.Engine/OperationContext/) | What an engine call carries about the call itself. Upstream's OperationContext. origin, runId and attemptId are members here: upstream's signal is the CancellationToken every engine call takes, and timeoutMs is Timeout (or the per-call timeout of a read, such as ObserveAsync). |
| [PageMembers](/api/E2E.Engine/PageMembers/) | What context shares with every screen of a web target: goto, url, and evaluate, on the tab the owner names. The context's name no screen, so they go to the tab shown; a screen's name that screen's tab. Read as context.Members&lt;PageMembers&gt;(). Upstream's PageMembers (web/src/page-members.ts), whose pageMembers builds them. |
| [ParsedKey](/api/E2E.Engine/ParsedKey/) | Upstream's ParsedKey (engine/contract.ts): one parsed press key: its modifiers, and either a named key or a single character. |
| [PendingErrors](/api/E2E.Engine/PendingErrors/) | The failures a handle reported as error events, on their way to the step they fail. One reported while a step run through StepAsync&lt;T&gt; that verifies (an assertion, waitForURL) is running aborts that step's call, so its wait ends at once and it fails with the reported error, even when its read matched, provided run observes the token it is handed. Core's own assertions and waitForURL check around the call instead (PendingFirstAsync): a report during a blocked read does not end that read at once. Any other waits for the next step that enters the handle, or for the settle: an action that opened a dialog (evaluate('confirm()')) still answers what the dialog's dismissal gave it. Upstream's PendingErrors (engine/pending-errors.ts). Safe for concurrent use: an engine reports from its own threads. StepAsync&lt;T&gt; serves the steps an engine's Extend builds, which the session wraps through PendingFirst and EngineResults.WithScreenSteps; the session's own calls use ThrowFirst() and ThrowOver. |
| [PointerAction](/api/E2E.Engine/PointerAction/) | One action PerformAtAsync carries out at a viewport point, with no node behind it: the pointer half of the action vocabulary, for a surface that has pixels and coordinates where the tree lists nothing (a canvas, a map, a desktop shell, a game), and for a test that names a point outright (Screen.TapAtAsync, Screen.SwipeAsync from one point to another, a tap's Position). The kinds are the pointer subset of LocatorAction with the same meanings; PointerAction.DragTo ends at a second point, and PointerAction.Swipe is a scroll gesture started at the point. PointerAction.SwipeTo is the one kind with no node form: the finger's path from the point to its target, a touch swipe on a device and a pointer drag on a document platform, which is distinct from PointerAction.DragTo where a platform holds before it drags. Upstream's PointerAction. |
| [PointerAction.DoubleTap](/api/E2E.Engine/PointerAction.DoubleTap/) |  |
| [PointerAction.DragTo](/api/E2E.Engine/PointerAction.DragTo/) |  |
| [PointerAction.Hover](/api/E2E.Engine/PointerAction.Hover/) |  |
| [PointerAction.LongPress](/api/E2E.Engine/PointerAction.LongPress/) | A hold. Without a duration the engine holds its own default. |
| [PointerAction.SecondaryTap](/api/E2E.Engine/PointerAction.SecondaryTap/) |  |
| [PointerAction.Swipe](/api/E2E.Engine/PointerAction.Swipe/) | A scroll gesture started at the point, as far as Momentum says. |
| [PointerAction.SwipeTo](/api/E2E.Engine/PointerAction.SwipeTo/) | A drag to another point. With a duration the finger takes that long to get there. |
| [PointerAction.Tap](/api/E2E.Engine/PointerAction.Tap/) |  |
| [ProviderRecordContext](/api/E2E.Engine/ProviderRecordContext/) | Handed to a provider's RecordAsync, once per attempt that records video. |
| [ProviderRecording](/api/E2E.Engine/ProviderRecording/) | A recording a provider's service makes of the browser or device it leased, as RecordAsync started it. |
| [ProviderRecordingResult](/api/E2E.Engine/ProviderRecordingResult/) | What a stopped recording became: a file the provider wrote into the directory it was given, by name (File), or a recording its service keeps, by http(s) URL and media type (Url and MediaType). |
| [ProviderRecordings](/api/E2E.Engine/ProviderRecordings/) | The recording seam a browser provider shares with the engine (upstream web provider-recording.ts): a hosted browser service recording the attempt itself, in place of the engine's own capture. A provider's RecordAsync starts a ProviderRecording for the lease the attempt rides; StopProviderRecordingAsync ends it and checks what the provider handed back, as a VideoSegment. |
| [ProviderRecordingStopContext](/api/E2E.Engine/ProviderRecordingStopContext/) | Handed to StopAsync, once per recording. |
| [ProviderRecordingTarget](/api/E2E.Engine/ProviderRecordingTarget/) | Where the attempt's recording lands and who made it, for StopProviderRecordingAsync. |
| [ResolveExpressionOptions](/api/E2E.Engine/ResolveExpressionOptions/) | Options for ResolveExpression: upstream's ResolveExpressionOptions (engine/resolve.ts). |
| [ResolveSecretOptions](/api/E2E.Engine/ResolveSecretOptions/) | What an engine asks of ResolveSecret beside the value. Upstream's ResolveSecretOptions. |
| [RevocableHandle&lt;T&gt;](/api/E2E.Engine/RevocableHandle-1/) | A value a handle drives until the handle is disposed: Value throws INVALID_STATE from the first dispose on, so a stale handle never reaches a surface the worker hands to the next one. Upstream's RevocableHandle (engine/revocable.ts), whose revocableHandle is the constructor. .NET-only differences: the dispose takes no options, since the closure that releases the value already holds what it needs, and a stale handle names the attempt it served (AttemptId), which a context kept past its attempt is checked against. |
| [RouteContinueOverrides](/api/E2E.Engine/RouteContinueOverrides/) | What ContinueAsync(RouteContinueOverrides) changes about the request before it goes to the network. |
| [RouteFulfillResponse](/api/E2E.Engine/RouteFulfillResponse/) | How FulfillAsync(RouteFulfillResponse) answers a request. Give at most one of Json, Body, or Path; none is an empty body. |
| [ScreenRoute](/api/E2E.Engine/ScreenRoute/) | Upstream's ScreenRoute (engine/session.ts): where the screens of an attempt go for its trace. Without a sink they are dropped, and nothing waits for them. |
| [SemanticNode](/api/E2E.Engine/SemanticNode/) | Upstream's SemanticNode (engine/contract.ts): one node of an engine's tree, in an observation and in what Locate answers. |
| [SemanticNodeStates](/api/E2E.Engine/SemanticNodeStates/) | Upstream's SemanticNode.states: the boolean states the platform reports. A null flag is absent: the platform does not say. Readonly is present only on a node that has a read-only state. Empty is whether the node holds nothing, reported on the nodes Locate returns, never in an observation, and never on a secure field. |
| [SessionObservation](/api/E2E.Engine/SessionObservation/) | Upstream's Observation (engine/surface.ts) as the session returns it: a semantic capture with a Tree, or a pixel-only capture with Pixels and no tree. |
| [SessionVideoSegment](/api/E2E.Engine/SessionVideoSegment/) | A video segment as the session hands it on (upstream's SessionVideoSegment): a file under the attempt's artifact directory, by relative path, or a link. |
| [SessionVideoSegmentFile](/api/E2E.Engine/SessionVideoSegmentFile/) | A video file under the attempt's artifact directory. |
| [SessionVideoSegmentLink](/api/E2E.Engine/SessionVideoSegmentLink/) | A recording a hosted service keeps, by URL: the report links to it and the runner never downloads it. |
| [Sweep](/api/E2E.Engine/Sweep/) | The release step every provider's SweepAsync shares, whatever its service calls a lease (upstream sweep.ts). |
| [SweepFailure](/api/E2E.Engine/SweepFailure/) | A lease whose release failed in ReleaseEachAsync, with its error's message (upstream SweepOutcome.failed). |
| [SweepOutcome](/api/E2E.Engine/SweepOutcome/) | What ReleaseEachAsync did with the leases a provider's sweep found (upstream SweepOutcome). |
| [Timing](/api/E2E.Engine/Timing/) | Cancellation with the engine error taxonomy (upstream engine/timing.ts). |
| [TraceViewport](/api/E2E.Engine/TraceViewport/) | Upstream's TraceViewport: the size of the viewport a capture was taken in, in CSS pixels. |
| [VideoFile](/api/E2E.Engine/VideoFile/) | A recorded video the session keeps. |
| [VideoLink](/api/E2E.Engine/VideoLink/) | A recording a hosted service keeps, by URL: the report links to it and the runner never downloads it. |
| [VideoSegment](/api/E2E.Engine/VideoSegment/) | One recorded video: the recording itself, which the session writes into the attempt's folder (VideoFile), or a recording a hosted service keeps and links to (VideoLink). |
| [ViewportIntersection](/api/E2E.Engine/ViewportIntersection/) | How much of a node's box is inside the viewport, after clipping by the viewport and by every ancestor that clips its content (a scroll container, overflow: hidden, a frame), as ViewportIntersection measures it. It says nothing about another node covering the box. Upstream's ViewportIntersection (engine/contract.ts). |
| [WebApp](/api/E2E.Engine/WebApp/) | App on a web target. A WebEngine target always declares app.url, so BaseUrl is always set. Upstream's WebApp (web/fixtures.ts). |
| [WebConnectOptions](/api/E2E.Engine/WebConnectOptions/) | Attach to a remote Chromium over CDP instead of launching one. Supplying ReconnectEndpoint opts into a persistent context instead. |
| [WebEngine](/api/E2E.Engine/WebEngine/) | Browser engine for the web target. It drives Chromium, Firefox, or WebKit through Playwright, reads a semantic tree (role, name, text, test id, state), and performs the same node actions the document engine does. Install browsers once with playwright.ps1 install chromium (or firefox, webkit) from this project's build output. |
| [WebEngineOptions](/api/E2E.Engine/WebEngineOptions/) | Options of the browser engine: how it drives the app. |
| [WebFixtures](/api/E2E.Engine/WebFixtures/) | What a context on a WebEngine holds beside Screen: App with its BaseUrl always set. Read it from context.Members&lt;WebFixtures&gt;() after a typed Launch.LaunchAsync&lt;WebFixtures&gt;. Upstream's WebFixtures (web/fixtures.ts). |
| [WebInitScript](/api/E2E.Engine/WebInitScript/) | A script every document runs before the page's own, in every tab and frame: JavaScript source, a file of it, or a function source the page calls. A string converts to source. |
| [WebMcp](/api/E2E.Engine/WebMcp/) | screen.webMcp: the tools a tab's page registers through WebMCP, listed and called from test code, and the launch settings that turn WebMCP on (upstream web/src/webmcp.ts). Read it from WebMcp. |
| [WebMcpAnnotations](/api/E2E.Engine/WebMcpAnnotations/) | Hints a page gives about one of its WebMCP tools. |
| [WebMcpTool](/api/E2E.Engine/WebMcpTool/) | A tool a page registered through WebMCP, as the page describes it. Upstream's WebMcpTool (web/src/webmcp.ts). |
| [WebMedia](/api/E2E.Engine/WebMedia/) | User preferences a page reads through @media rules and matchMedia, as Playwright's emulateMedia sets them. A feature left null keeps the browser's own value, or the one an earlier call set. |
| [WebRequest](/api/E2E.Engine/WebRequest/) | A request the page made: what a route handler reads as Request and WaitForRequestAsync returns. |
| [WebScreencastOptions](/api/E2E.Engine/WebScreencastOptions/) | How the engine's own screencast of the page records an attempt that records video: the frame size and the JPEG quality of the frames it encodes. Which attempts record is the config's video, not an engine option. Upstream's WebScreencastOptions. |
| [WebScreenMembers](/api/E2E.Engine/WebScreenMembers/) | What each screen of a web target adds to PageMembers: the engine's own queries on it, Locator and FrameLocator(string). Read as screen.Members&lt;WebScreenMembers&gt;(). Upstream's WebScreenMembers (fixtures.ts), whose screenMembers (page-members.ts) builds them. |
| [WebViewport](/api/E2E.Engine/WebViewport/) | A page size in CSS pixels. |

## Structs

| Type | Summary |
| --- | --- |
| [ClockCall](/api/E2E.Engine/ClockCall/) | One clock call with its argument resolved to milliseconds, as a replacement context replays it; a call that failed after Playwright logged it counts too (upstream's ClockCall). |
| [ClockTicks](/api/E2E.Engine/ClockTicks/) | A span of time for Browser.Clock (upstream's ClockTicks): milliseconds, or an 'ss', 'mm:ss', or 'hh:mm:ss' string. A fraction of a millisecond is dropped. |
| [ClockTime](/api/E2E.Engine/ClockTime/) | A point in time for Browser.Clock (upstream's ClockTime): epoch milliseconds, a string a Date parses, or a DateTimeOffset. A fraction of a millisecond is dropped. |
| [Point](/api/E2E.Engine/Point/) | A point of the viewport, in the space Rect is in and PerformAtAsync dispatches in. Upstream's ViewportPoint. |

## Interfaces

| Type | Summary |
| --- | --- |
| [IAttemptTab](/api/E2E.Engine/IAttemptTab/) | One tab of the attempt as an engine session hands it out (upstream's AttemptTab). A session reads and acts on it through IBrowserSession. |
| [IBrowserProvider](/api/E2E.Engine/IBrowserProvider/) | A source of hosted browsers: the seam a hosted browser service plugs into (upstream BrowserProvider). In Worker scope AcquireAsync is called once per worker slot, for every slot at once, in the runner; a worker whose browser drops calls it again, from its own process, for a replacement. In Attempt scope every attempt start calls it from the worker. ReleaseAsync is called exactly once per lease, by the process that acquired it, also after an acquire of another slot failed; a worker that dies first never calls it, and SweepAsync releases what it left. A provider must not rely on runner-process state to serve a request from a worker. Nothing here knows any vendor. |
| [IBrowserRoute](/api/E2E.Engine/IBrowserRoute/) | One intercepted request, as an engine hands it to a route handler. The harness has already validated each decision and takes at most one. |
| [IBrowserSession](/api/E2E.Engine/IBrowserSession/) | The browser-shaped surface an engine session can add on top of IEngineSession. The Browser fixture uses it, and fails with UNSUPPORTED_CAPABILITY when the session does not implement it. The harness has already validated every argument. |
| [IDisposableEngine](/api/E2E.Engine/IDisposableEngine/) | An engine with upstream's optional dispose hook (declared in engine/index.ts): worker shutdown within the cleanup budget, where the engine releases what its workers hold, or keeps the run-owned part of it when ReuseSignal is live. .NET-only name: upstream's engine has the member in the same contract as prepare and finish. |
| [IDoctorEngine](/api/E2E.Engine/IDoctorEngine/) | An engine with upstream's optional doctor hook (declared in engine/index.ts): what e2e doctor asks once per target, instead of starting a run. Without it the target gets one engine check with status skip. .NET-only name: upstream's Engine declares the member, and the port keeps its optional hooks in their own interfaces (IPreparableEngine), so an engine without the hook compiles unchanged. |
| [IEngine](/api/E2E.Engine/IEngine/) | The body of one target. Core knows this contract and never an engine's internals. Version is the engine version. It is not part of the replay cache key: a recording re-finds its nodes at replay. |
| [IEngine&lt;TFixtures&gt;](/api/E2E.Engine/IEngine-1/) | An engine that contributes fixtures to the contexts opened on it, which LaunchAsync&lt;T&gt; reads back as context.Members&lt;TFixtures&gt;(); the launched context itself is a plain Context. Upstream's EngineHandle&lt;Fixtures&gt; (defineEngine&lt;Fixtures&gt;). |
| [IEngineDefinition](/api/E2E.Engine/IEngineDefinition/) | The static facts of a v2 Engine&lt;T&gt;: its name, version and platform, the secrets its options hold, and its optional Validate and Doctor. A Engine&lt;T&gt; implements it, so a target can carry an engine without naming its worker data type. |
| [IEngineFixtureHost](/api/E2E.Engine/IEngineFixtureHost/) | An engine session that contributes a fixture, which the harness tells about the attempt when it starts. .NET-only: upstream's engine declares fixtures, factories the harness calls with an EngineFixtureContext; the port's session builds its own fixture (Device), so this hands it the context. |
| [IEngineSession](/api/E2E.Engine/IEngineSession/) | One attempt's session with the app. Disposed at the end of the attempt, after afterEach. |
| [IPreparableEngine](/api/E2E.Engine/IPreparableEngine/) | An engine with upstream's optional prepare and finish hooks (declared in engine/index.ts): what a run provisions once per target before any worker starts, such as a hosted device, and gives back after the last worker ended, so the provisioning happens once per run instead of per worker. The run's own path calls them: Runner.RunAsync and the run fixtures of E2E.NUnit and E2E.XUnit.V3 prepare each engine once and finish it when the run ends, and a host that starts the engine on its own, as e2e explore and e2e mcp do, calls them around the one attempt (upstream's openStandaloneAttempt), prepare when the session opens and finish when it closes, on every path. .NET-only name: upstream tests the engine handle for the members. WebEngine does not implement it, because it leases for the attempt it starts. |
| [ISessionApp](/api/E2E.Engine/ISessionApp/) | Upstream's SessionApp: the app's session hooks, each failing with UNSUPPORTED_CAPABILITY when the engine lacks it. |
| [ISessionArtifacts](/api/E2E.Engine/ISessionArtifacts/) | Upstream's SessionArtifacts: the screenshot, and video started and stopped together when the engine declares them. |
| [ISessionKeyboard](/api/E2E.Engine/ISessionKeyboard/) | Upstream's SessionKeyboard: typing, pressing, and dismissing for whatever holds focus. |
| [ISessionWindows](/api/E2E.Engine/ISessionWindows/) | The session's tabs or windows (EngineScreensSpec). Named Windows here, since Screens is the trace's route. Each member fails with UNSUPPORTED_CAPABILITY when the engine lacks it. Upstream's SessionWindows. |
| [ITargetSession](/api/E2E.Engine/ITargetSession/) | Upstream's TargetSession (engine/surface.ts): the internal session surface the harness consumes for one attempt. It is produced only by CreateEngineSession(EngineSessionOptions), the engine-to-session adapter, so revision minting, staleness checks, and capability gating exist once. |

## Enums

| Type | Summary |
| --- | --- |
| [BrowserName](/api/E2E.Engine/BrowserName/) | A browser the engine launches (upstream BrowserName). |
| [BrowserProtocol](/api/E2E.Engine/BrowserProtocol/) | The protocol a leased browser's endpoint speaks. .NET-only: upstream's lease always carries a CDP endpoint. |
| [BrowserProviderScope](/api/E2E.Engine/BrowserProviderScope/) | How long a lease lives. Worker (the default) is one browser per worker slot, acquired in prepare and released in finish. Attempt is a fresh browser per attempt, acquired when the attempt starts and released when it ends, reconnected through the lease's ReconnectEndpoint after a transport drop. |
| [ClockMethod](/api/E2E.Engine/ClockMethod/) | The clock calls a test makes (upstream's ClockCall['method']). |
| [DialogType](/api/E2E.Engine/DialogType/) | The kind of a native dialog, independent of its message (upstream's Dialog['type']). |
| [EngineCapabilities](/api/E2E.Engine/EngineCapabilities/) | Capabilities the harness reads off an engine. An engine never calls a model. |
| [EngineDoctorStatus](/api/E2E.Engine/EngineDoctorStatus/) | How one finding of an engine's doctor went. Upstream's EngineDoctorCheck.status, a union of four strings. .NET-only name: a C# union has to be a type. |
| [KeyModifier](/api/E2E.Engine/KeyModifier/) | A key held for a click, as a Shift-click extends a selection. Upstream's KeyModifier (engine/contract.ts). ControlOrMeta is Control, or Meta on macOS. |
| [Momentum](/api/E2E.Engine/Momentum/) | Fling strength of a swipe: how far the gesture travels. Upstream's Momentum (none, slow, fast). |
| [OperationOrigin](/api/E2E.Engine/OperationOrigin/) | Who acts: a test's own deterministic step, or the agent acting on a screen it observed. A deterministic step verifies its outcome with expect, so an engine may act as soon as the target holds still. An agent reads the screen right after acting, so an engine may wait for the transition to end first. .NET-only: upstream's origin is the string union 'test' \| 'agent'. |
| [PixelsWithheld](/api/E2E.Engine/PixelsWithheld/) | Upstream's PixelsWithheld (engine/surface.ts): why pixels a caller asked for are not part of an observation. |
| [ScrollDirection](/api/E2E.Engine/ScrollDirection/) | Which way a scroll moves the content into view. Down reveals what is below. |
| [ScrollEdge](/api/E2E.Engine/ScrollEdge/) | An edge of a scroll container, which LocatorAction.ScrollTo scrolls to. Upstream's ScrollEdge (SCROLL_EDGES). |
| [TextQuery](/api/E2E.Engine/TextQuery/) | What a text query reads. Upstream's ResolveExpressionOptions.textQuery. |
| [WebColorScheme](/api/E2E.Engine/WebColorScheme/) | The prefers-color-scheme a page reports. |
| [WebReducedMotion](/api/E2E.Engine/WebReducedMotion/) | The prefers-reduced-motion a page reports. |

## Delegates

| Type | Summary |
| --- | --- |
| [CallFailureTranslation](/api/E2E.Engine/CallFailureTranslation/) | Maps what a call failed with onto the engine taxonomy; committed says input may already have reached the app. Upstream's CallFailureTranslation. |
| [CustomResolver](/api/E2E.Engine/CustomResolver/) | The type of Custom: a custom node, the candidates it searches, and a function that resolves another expression over the same range. .NET-only: C# names the function type TypeScript writes inline. |

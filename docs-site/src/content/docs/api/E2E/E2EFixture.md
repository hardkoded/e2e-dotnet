---
title: "E2EFixture"
description: "The part of a test base class that every test framework shares. It holds the settings and starts one E2ESession per test. A framework adapter, such as E2E.NU..."
editUrl: false
prev: false
next: false
sidebar:
  label: "E2EFixture"
  hidden: true
---

<a id="E2E_E2EFixture"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public abstract class E2EFixture
```


The part of a test base class that every test framework shares. It holds the settings and
starts one [E2ESession](/api/E2E/E2ESession/) per test. A framework adapter, such as `E2E.NUnit.E2ETest`,
calls `StartSessionAsync` before the test body and commits the session from the
framework's result after it.

&lt;p&gt;
Settings come from [Config](#E2E_E2EFixture_Config), the nearest `e2e.config.json` above the
test assembly or the working directory. Override a property to change one value for a fixture.
&lt;/p&gt;

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Derived:** [E2ETest](/api/E2E.NUnit/E2ETest/), [E2ETest](/api/E2E.TUnit/E2ETest/), [E2ETest](/api/E2E.XUnit.V3/E2ETest/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/E2EFixture.cs)

## Properties

<a id="E2E_E2EFixture_ActionTimeout_"></a>
<a id="E2E_E2EFixture_ActionTimeout"></a>

### ActionTimeout


```csharp
protected virtual TimeSpan ActionTimeout { get; }
```


**Value:** [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan)

<a id="E2E_E2EFixture_Agent_"></a>
<a id="E2E_E2EFixture_Agent"></a>

### Agent


```csharp
protected Agent Agent { get; }
```


**Value:** [Agent](/api/E2E/Agent/)

<a id="E2E_E2EFixture_AgentContext_"></a>
<a id="E2E_E2EFixture_AgentContext"></a>

### AgentContext


```csharp
protected virtual string? AgentContext { get; }
```


`agents.default.context`: project context told to every model call.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_E2EFixture_AgentExecutor_"></a>
<a id="E2E_E2EFixture_AgentExecutor"></a>

### AgentExecutor


```csharp
protected virtual IStepExecutor? AgentExecutor { get; }
```


The custom brain of `agents.default`, upstream's `executor`. None by default: an executor is code, so the config file cannot name one.
With one, [AgentSystem](#E2E_E2EFixture_AgentSystem) and [AgentTools](#E2E_E2EFixture_AgentTools) must be unset.

**Value:** [IStepExecutor](/api/E2E/IStepExecutor/)

<a id="E2E_E2EFixture_AgentSystem_"></a>
<a id="E2E_E2EFixture_AgentSystem"></a>

### AgentSystem


```csharp
protected virtual string? AgentSystem { get; }
```


`agents.default.system`: text appended to the act rules.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_E2EFixture_AgentToolFactories_"></a>
<a id="E2E_E2EFixture_AgentToolFactories"></a>

### AgentToolFactories


```csharp
protected virtual IReadOnlyDictionary<string, AgentToolFactory>? AgentToolFactories { get; }
```


The tools of `agents.default` built from the config's services (upstream's `({ services }) => defineTool(...)` entries of `tools`). None by default. See [ToolFactories](/api/E2E/AgentOptions/#E2E_AgentOptions_ToolFactories).

**Value:** [IReadOnlyDictionary&lt;string, AgentToolFactory&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_E2EFixture_AgentTools_"></a>
<a id="E2E_E2EFixture_AgentTools"></a>

### AgentTools


```csharp
protected virtual IReadOnlyDictionary<string, AgentTool>? AgentTools { get; }
```


The project tools of `agents.default`, offered to the model beside the agent's own. None by default; a device test passes `MobileTools.Create(engine)`.

**Value:** [IReadOnlyDictionary&lt;string, AgentTool&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_E2EFixture_AiTrace_"></a>
<a id="E2E_E2EFixture_AiTrace"></a>

### AiTrace


```csharp
protected virtual bool AiTrace { get; }
```


`E2E_AI_TRACE`: when set to `1` or `true`, the port's counterpart of `--ai-trace`. Each test records every model call
as OpenTelemetry spans. The process writes them to `ai-trace-<process id>.json` next to the results directory
(`.e2e` by default) as local OTLP JSON that OpenTelemetry backends read. Override to turn it on in code.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_E2EFixture_AllPermissions_"></a>
<a id="E2E_E2EFixture_AllPermissions"></a>

### AllPermissions


```csharp
protected virtual bool AllPermissions { get; }
```


The target's `app.permissions: 'all'`.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_E2EFixture_App_"></a>
<a id="E2E_E2EFixture_App"></a>

### App


```csharp
protected App App { get; }
```


**Value:** [App](/api/E2E/App/)

<a id="E2E_E2EFixture_ArtifactStore_"></a>
<a id="E2E_E2EFixture_ArtifactStore"></a>

### ArtifactStore


```csharp
protected virtual IArtifactStore? ArtifactStore { get; }
```


`artifacts.store`: the host store every produced artifact is handed to. None by default: a store is code, so the config file cannot name one
([WithArtifactStore(IArtifactStore)](/api/E2E/E2EConfig/#E2E_E2EConfig_WithArtifactStore_E2E_IArtifactStore_) sets it on the config, or override this).

**Value:** [IArtifactStore](/api/E2E/IArtifactStore/)

<a id="E2E_E2EFixture_AssertionTimeout_"></a>
<a id="E2E_E2EFixture_AssertionTimeout"></a>

### AssertionTimeout


```csharp
protected virtual TimeSpan AssertionTimeout { get; }
```


**Value:** [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan)

<a id="E2E_E2EFixture_BaseUrl_"></a>
<a id="E2E_E2EFixture_BaseUrl"></a>

### BaseUrl


```csharp
protected virtual string? BaseUrl { get; }
```


The `app.url` of the target.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_E2EFixture_CacheDirectory_"></a>
<a id="E2E_E2EFixture_CacheDirectory"></a>

### CacheDirectory


```csharp
protected virtual string CacheDirectory { get; }
```


`cache.dir`, resolved against the config directory.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_E2EFixture_CacheMode_"></a>
<a id="E2E_E2EFixture_CacheMode"></a>

### CacheMode


```csharp
protected virtual CacheMode CacheMode { get; }
```


`cache.mode`. Unset, it is read-write locally and read-only in CI.

**Value:** [CacheMode](/api/E2E/CacheMode/)

<a id="E2E_E2EFixture_CacheStore_"></a>
<a id="E2E_E2EFixture_CacheStore"></a>

### CacheStore


```csharp
protected virtual IStepCache? CacheStore { get; }
```


`cache.store`: the store that replaces the file store at [CacheDirectory](#E2E_E2EFixture_CacheDirectory). None by default; [WithCacheStore(IStepCache)](/api/E2E/E2EConfig/#E2E_E2EConfig_WithCacheStore_E2E_IStepCache_) sets it on the config.

**Value:** [IStepCache](/api/E2E/IStepCache/)

<a id="E2E_E2EFixture_CacheStrict_"></a>
<a id="E2E_E2EFixture_CacheStrict"></a>

### CacheStrict


```csharp
protected virtual bool CacheStrict { get; }
```


`cache.strict`.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_E2EFixture_CleanupTimeout_"></a>
<a id="E2E_E2EFixture_CleanupTimeout"></a>

### CleanupTimeout


```csharp
protected virtual TimeSpan CleanupTimeout { get; }
```


**Value:** [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan)

<a id="E2E_E2EFixture_Config_"></a>
<a id="E2E_E2EFixture_Config"></a>

### Config


```csharp
protected virtual E2EConfig Config { get; }
```


The discovered `e2e.config.json`, or the defaults when there is none. Loaded once per test run.

**Value:** [E2EConfig](/api/E2E/E2EConfig/)

<a id="E2E_E2EFixture_Context_"></a>
<a id="E2E_E2EFixture_Context"></a>

### Context


```csharp
protected TestContext Context { get; }
```


**Value:** [TestContext](/api/E2E/TestContext/)

<a id="E2E_E2EFixture_Debug_"></a>
<a id="E2E_E2EFixture_Debug"></a>

### Debug


```csharp
protected virtual bool Debug { get; }
```


`E2E_DEBUG`: when set to `1` or `true`, the port's counterpart of `--debug`. Each test prints its phase
timings to stderr and keeps the transcript of every agent step. Override to turn it on in code.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_E2EFixture_ForceSignal_"></a>
<a id="E2E_E2EFixture_ForceSignal"></a>

### ForceSignal


```csharp
protected virtual CancellationToken ForceSignal { get; }
```


Upstream's `forceSignal` (a second Ctrl+C): aborts the stop signal of the services the run starts. Never fires unless the run gives one.

**Value:** [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken)

<a id="E2E_E2EFixture_IgnoreSnapshots_"></a>
<a id="E2E_E2EFixture_IgnoreSnapshots"></a>

### IgnoreSnapshots


```csharp
protected virtual bool IgnoreSnapshots { get; }
```


`ignoreSnapshots` (or `E2E_IGNORE_SNAPSHOTS=1`, upstream's `--ignore-snapshots`): every `ToHaveScreenshotAsync` passes without
reading the screen or a stored screenshot, and writes nothing, [UpdateSnapshots](#E2E_E2EFixture_UpdateSnapshots) too.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_E2EFixture_JudgmentTimeout_"></a>
<a id="E2E_E2EFixture_JudgmentTimeout"></a>

### JudgmentTimeout


```csharp
protected virtual TimeSpan JudgmentTimeout { get; }
```


`agents.default.judgmentTimeout`.

**Value:** [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan)

<a id="E2E_E2EFixture_LaunchTimeout_"></a>
<a id="E2E_E2EFixture_LaunchTimeout"></a>

### LaunchTimeout


```csharp
protected virtual TimeSpan LaunchTimeout { get; }
```


**Value:** [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan)

<a id="E2E_E2EFixture_MaxContextBytes_"></a>
<a id="E2E_E2EFixture_MaxContextBytes"></a>

### MaxContextBytes


```csharp
protected virtual int MaxContextBytes { get; }
```


`agents.default.maxContextBytes`.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_E2EFixture_MaxInputTokens_"></a>
<a id="E2E_E2EFixture_MaxInputTokens"></a>

### MaxInputTokens


```csharp
protected virtual int MaxInputTokens { get; }
```


`agents.default.maxInputTokens`.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_E2EFixture_MaxModelCalls_"></a>
<a id="E2E_E2EFixture_MaxModelCalls"></a>

### MaxModelCalls


```csharp
protected virtual int MaxModelCalls { get; }
```


`agents.default.maxModelCalls`.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_E2EFixture_MaxObservationBytes_"></a>
<a id="E2E_E2EFixture_MaxObservationBytes"></a>

### MaxObservationBytes


```csharp
protected virtual int MaxObservationBytes { get; }
```


`agents.default.maxObservationBytes`.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_E2EFixture_MaxSteps_"></a>
<a id="E2E_E2EFixture_MaxSteps"></a>

### MaxSteps


```csharp
protected virtual int MaxSteps { get; }
```


`agents.default.maxSteps`: actions one `ActAsync` may take. `ActOptions.MaxSteps` can only lower it.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_E2EFixture_Permissions_"></a>
<a id="E2E_E2EFixture_Permissions"></a>

### Permissions


```csharp
protected virtual IReadOnlyDictionary<string, AppPermissionState>? Permissions { get; }
```


The `app.permissions` of the target: the browser permissions every page of a web attempt holds.

**Value:** [IReadOnlyDictionary&lt;string, AppPermissionState&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_E2EFixture_ProjectRoot_"></a>
<a id="E2E_E2EFixture_ProjectRoot"></a>

### ProjectRoot


```csharp
protected virtual string ProjectRoot { get; }
```


Anchors the files a test names, such as a route's fulfill path. Defaults to the config's directory.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_E2EFixture_ProviderOptions_"></a>
<a id="E2E_E2EFixture_ProviderOptions"></a>

### ProviderOptions


```csharp
protected virtual IReadOnlyDictionary<string, JsonElement>? ProviderOptions { get; }
```


`agents.default.providerOptions`.

**Value:** [IReadOnlyDictionary&lt;string, JsonElement&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_E2EFixture_ReplayTimeout_"></a>
<a id="E2E_E2EFixture_ReplayTimeout"></a>

### ReplayTimeout


```csharp
protected virtual TimeSpan ReplayTimeout { get; }
```


How long a replay waits for each recorded target and for the recorded end state.

**Value:** [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan)

<a id="E2E_E2EFixture_Request_"></a>
<a id="E2E_E2EFixture_Request"></a>

### Request


```csharp
protected APIRequest Request { get; }
```


The `request` fixture: HTTP calls from the test, each one a step in the report (upstream's `request` fixture).

**Value:** [APIRequest](/api/E2E/APIRequest/)

<a id="E2E_E2EFixture_ResultsDirectory_"></a>
<a id="E2E_E2EFixture_ResultsDirectory"></a>

### ResultsDirectory


```csharp
protected virtual string? ResultsDirectory { get; }
```


Where a failed screenshot comparison puts its diff, actual, and expected images. Defaults to `results` under the config's `output` (`.e2e` by default).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_E2EFixture_RunAgent_"></a>
<a id="E2E_E2EFixture_RunAgent"></a>

### RunAgent


```csharp
protected virtual string? RunAgent { get; }
```


`E2E_AGENT`: the agent that calls use when neither the call nor the test ([AgentAttribute](/api/E2E/AgentAttribute/)) names one,
the port's counterpart of `--agent`. Unset, it is `default`. Override to set it in code.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_E2EFixture_RunEnvironment_"></a>
<a id="E2E_E2EFixture_RunEnvironment"></a>

### RunEnvironment


```csharp
protected virtual IReadOnlyDictionary<string, string?> RunEnvironment { get; }
```


The environment this run's workers and services resolve against, under what prepare leaves them. Defaults to the process's. A service
reads it in [Env](/api/E2E/ServiceStartContext/#E2E_ServiceStartContext_Env); runs in one process share a service only when their environments are the same.

**Value:** [IReadOnlyDictionary&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_E2EFixture_Screen_"></a>
<a id="E2E_E2EFixture_Screen"></a>

### Screen


```csharp
protected Screen Screen { get; }
```


**Value:** [Screen](/api/E2E/Screen/)

<a id="E2E_E2EFixture_Secrets_"></a>
<a id="E2E_E2EFixture_Secrets"></a>

### Secrets


```csharp
protected Secrets Secrets { get; }
```


Secrets declared in the config, with `E2E_SECRET_{NAME}` overrides.

**Value:** [Secrets](/api/E2E/Secrets/)

<a id="E2E_E2EFixture_StepTimeout_"></a>
<a id="E2E_E2EFixture_StepTimeout"></a>

### StepTimeout


```csharp
protected virtual TimeSpan StepTimeout { get; }
```


How long one `ActAsync` may run unless its options say otherwise. A .NET-only setting.

**Value:** [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan)

<a id="E2E_E2EFixture_TargetName_"></a>
<a id="E2E_E2EFixture_TargetName"></a>

### TargetName


```csharp
protected virtual string TargetName { get; }
```


The name of the target: the only one the config declares, and the target part of a stored screenshot's file name. Override it when the config declares several.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_E2EFixture_TestTimeout_"></a>
<a id="E2E_E2EFixture_TestTimeout"></a>

### TestTimeout


```csharp
protected virtual TimeSpan TestTimeout { get; }
```


**Value:** [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan)

<a id="E2E_E2EFixture_Trace_"></a>
<a id="E2E_E2EFixture_Trace"></a>

### Trace


```csharp
protected virtual ResolvedRecording Trace { get; }
```


`trace` for the target: `E2E_TRACE`, else the target's `trace`, else the config's `trace`, else
`retain-on-failure`. Override to set it for one fixture.

**Value:** [ResolvedRecording](/api/E2E/ResolvedRecording/)

<a id="E2E_E2EFixture_UpdateSnapshots_"></a>
<a id="E2E_E2EFixture_UpdateSnapshots"></a>

### UpdateSnapshots


```csharp
protected virtual bool UpdateSnapshots { get; }
```


`E2E_UPDATE_SNAPSHOTS`: when set to `1`, `ToHaveScreenshotAsync` writes each stored screenshot it
finds missing or different, and passes. Override to turn it on in code.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_E2EFixture_Video_"></a>
<a id="E2E_E2EFixture_Video"></a>

### Video


```csharp
protected virtual ResolvedRecording Video { get; }
```


`video` for the target: `E2E_VIDEO`, else the target's `video`, else the config's `video`, else
`off`. Override to set it for one fixture.

**Value:** [ResolvedRecording](/api/E2E/ResolvedRecording/)

<a id="E2E_E2EFixture_WebContext_"></a>
<a id="E2E_E2EFixture_WebContext"></a>

### WebContext


```csharp
protected WebContext WebContext { get; }
```


The test's context on a web target, with the browser's members flat on it (`WebContext.GotoAsync`, `WebContext.Locator`). Throws
[InvalidOperationException](https://learn.microsoft.com/dotnet/api/system.invalidoperationexception) on a target that is not a web one. .NET-only: upstream's `context` narrows to the engine's
context type, which a C# base class cannot do through [Context](#E2E_E2EFixture_Context).

**Value:** [WebContext](/api/E2E/WebContext/)

## Methods

<a id="E2E_E2EFixture_CaptureFailureEvidenceAsync_"></a>
<a id="E2E_E2EFixture_CaptureFailureEvidenceAsync_System_Exception_"></a>

### CaptureFailureEvidenceAsync(Exception)


```csharp
protected Task CaptureFailureEvidenceAsync(Exception error)
```


Looks at the app now, for an adapter to call when the test body has failed and before the test's own teardown runs,
so a teardown that navigates away cannot replace the evidence. See [CaptureFailureEvidenceAsync(Exception)](/api/E2E/E2ESession/#E2E_E2ESession_CaptureFailureEvidenceAsync_System_Exception_).
Does nothing when setup never started a session.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `error` | [Exception](https://learn.microsoft.com/dotnet/api/system.exception) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_E2EFixture_CreateAgents_"></a>
<a id="E2E_E2EFixture_CreateAgents"></a>

### CreateAgents()


```csharp
protected virtual IReadOnlyDictionary<string, AgentOptions> CreateAgents()
```


The named agents besides `default`, picked per call with the `Agent` option.
Defaults to every other `agents.<name>` entry in the config.

**Returns:** [IReadOnlyDictionary&lt;string, AgentOptions&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_E2EFixture_CreateEngine_"></a>
<a id="E2E_E2EFixture_CreateEngine"></a>

### CreateEngine()


```csharp
protected virtual IEngine? CreateEngine()
```


An in-tree [IEngine](/api/E2E.Engine/IEngine/) this fixture runs, when the target declares none and neither [CreateEngineDefinition()](#E2E_E2EFixture_CreateEngineDefinition) nor
[CreateEngineHandle()](#E2E_E2EFixture_CreateEngineHandle) returns one. Null, the default, runs the web engine of [Create(WebEngineOptions)](/api/E2E.Engine/WebEngine/#E2E_Engine_WebEngine_Create_E2E_Engine_WebEngineOptions_).
Prefer [CreateEngineDefinition()](#E2E_E2EFixture_CreateEngineDefinition) for a new engine: this goes with [IEngine](/api/E2E.Engine/IEngine/). The base returned a
[WebEngineAdapter](/api/E2E.Engine/WebEngineAdapter/) before, so an override that wraps the engine creates one itself instead of calling the base.

**Returns:** [IEngine](/api/E2E.Engine/IEngine/)

<a id="E2E_E2EFixture_CreateEngineDefinition_"></a>
<a id="E2E_E2EFixture_CreateEngineDefinition"></a>

### CreateEngineDefinition()


```csharp
protected virtual IEngineDefinition? CreateEngineDefinition()
```


The v2 engine this fixture runs, served as it is, when the target declares none. Override to supply an `Engine<T>` instead of
[CreateEngine()](#E2E_E2EFixture_CreateEngine). A web engine ([Create(WebEngineOptions)](/api/E2E.Engine/WebEngine/#E2E_Engine_WebEngine_Create_E2E_Engine_WebEngineOptions_)) starts and ends with each attempt. .NET-only: upstream's target holds its engine, and a test base class has no config to put one in.

**Returns:** [IEngineDefinition](/api/E2E.Engine/IEngineDefinition/)

<a id="E2E_E2EFixture_CreateEngineHandle_"></a>
<a id="E2E_E2EFixture_CreateEngineHandle"></a>

### CreateEngineHandle()


```csharp
protected virtual EngineHandle? CreateEngineHandle()
```


The engine handle this fixture runs, served as it is, when the target declares none. Override to supply one instead of
[CreateEngine()](#E2E_E2EFixture_CreateEngine). .NET-only: upstream's engines are handles, so a fixture there creates no engine.

**Returns:** [EngineHandle](/api/E2E.Engine/EngineHandle/)

<a id="E2E_E2EFixture_CreateJudge_"></a>
<a id="E2E_E2EFixture_CreateJudge"></a>

### CreateJudge()


```csharp
protected virtual IAgentModel? CreateJudge()
```


The judge for `agents.default`: `agents.default.judge`, or null to judge with [CreateModel()](#E2E_E2EFixture_CreateModel).

**Returns:** [IAgentModel](/api/E2E/IAgentModel/)

<a id="E2E_E2EFixture_CreateModel_"></a>
<a id="E2E_E2EFixture_CreateModel"></a>

### CreateModel()


```csharp
protected virtual IAgentModel? CreateModel()
```


The model for `agents.default`, or null when the config sets no model.

**Returns:** [IAgentModel](/api/E2E/IAgentModel/)

<a id="E2E_E2EFixture_LaunchAsync_"></a>
<a id="E2E_E2EFixture_LaunchAsync_E2E_TestLaunchOptions_"></a>

### LaunchAsync(TestLaunchOptions)


```csharp
protected Task<Context> LaunchAsync(TestLaunchOptions options)
```


The `launch` fixture: another client in this test. See [LaunchAsync(TestLaunchOptions)](/api/E2E/E2ESession/#E2E_E2ESession_LaunchAsync_E2E_TestLaunchOptions_).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [TestLaunchOptions](/api/E2E/TestLaunchOptions/) |  |

**Returns:** [Task&lt;Context&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_E2EFixture_SaveSessionAsync_"></a>
<a id="E2E_E2EFixture_SaveSessionAsync_System_String_System_Threading_CancellationToken_"></a>

### SaveSessionAsync(string, CancellationToken)


```csharp
protected Task SaveSessionAsync(string name, CancellationToken cancellationToken = default)
```


Saves the app's state under `name` for tests that restore it with [E2ESessionAttribute](/api/E2E/E2ESessionAttribute/). Upstream's
`session.save(name)` (.NET-only shape: a method of the test base class, as the port has no fixtures object). Only a setup test
can call it, once for each name it declares. The session lasts one run. It holds what the app keeps in the browser (cookies, local
storage, IndexedDB), not what the server keeps, and it checks nothing: assert that sign-in worked before you save.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `name` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_E2EFixture_SettleAttemptAsync_"></a>
<a id="E2E_E2EFixture_SettleAttemptAsync_System_Threading_CancellationToken_"></a>

### SettleAttemptAsync(CancellationToken)


```csharp
protected Task SettleAttemptAsync(CancellationToken cancellationToken = default)
```


Collects the failure a route or dialog handler raised where no step awaited it, for an adapter to call when the test body has
settled and again after the teardown, before the verdict. See [SettleAttemptAsync(CancellationToken)](/api/E2E/E2ESession/#E2E_E2ESession_SettleAttemptAsync_System_Threading_CancellationToken_). Does nothing when setup
never started a session.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_E2EFixture_StartSessionAsync_"></a>
<a id="E2E_E2EFixture_StartSessionAsync_System_String_System_Int32_System_Action_E2E_TestException__System_Func_System_Boolean__System_Threading_CancellationToken_System_Reflection_MethodBase_System_Int32_"></a>

### `StartSessionAsync(string, int, Action<TestException>?, Func<bool>, CancellationToken, MethodBase?, int)`


```csharp
protected Task StartSessionAsync(string title, int attempt, Action<TestException>? onSoftFailure, Func<bool> testFailed, CancellationToken cancellationToken, MethodBase? testMethod = null, int repeat = 0)
```


Starts the session for one test. `title` is the cache identity,
`attempt` is 1 for a first attempt, `onSoftFailure` reports
an `Expect.Soft` failure to the framework (null keeps them on the session), and
`testFailed` says whether the framework already failed the test.
`testMethod` is the test's method, which carries its [AgentAttribute](/api/E2E/AgentAttribute/) and [AgentContextAttribute](/api/E2E/AgentContextAttribute/).
`repeat` is which run of the test this is under the framework's `[Repeat]`, 0 for the first; upstream's `pair.repeat`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `title` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `attempt` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `onSoftFailure` | [Action&lt;TestException&gt;](https://learn.microsoft.com/dotnet/api/system.action-1) |  |
| `testFailed` | [Func&lt;bool&gt;](https://learn.microsoft.com/dotnet/api/system.func-1) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |
| `testMethod` | [MethodBase](https://learn.microsoft.com/dotnet/api/system.reflection.methodbase) |  |
| `repeat` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_E2EFixture_TakeSession_"></a>
<a id="E2E_E2EFixture_TakeSession"></a>

### TakeSession()


```csharp
protected E2ESession? TakeSession()
```


Hands the running session to the adapter to complete and dispose, or null when setup never started one.

**Returns:** [E2ESession](/api/E2E/E2ESession/)

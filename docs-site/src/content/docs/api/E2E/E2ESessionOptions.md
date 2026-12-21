---
title: "E2ESessionOptions"
description: "How to open one E2ESession. Retries set Attempt above 1 so the cache records but does not replay, except under CacheStrict, where every attempt replays."
editUrl: false
prev: false
next: false
sidebar:
  label: "E2ESessionOptions"
  hidden: true
---

<a id="E2E_E2ESessionOptions"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed record E2ESessionOptions : IEquatable<E2ESessionOptions>
```


How to open one [E2ESession](/api/E2E/E2ESession/). Retries set [Attempt](#E2E_E2ESessionOptions_Attempt) above 1 so the cache records but does not replay, except under [CacheStrict](#E2E_E2ESessionOptions_CacheStrict), where every attempt replays.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;E2ESessionOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/E2ESession.cs)

## Properties

<a id="E2E_E2ESessionOptions_ActionTimeout_"></a>
<a id="E2E_E2ESessionOptions_ActionTimeout"></a>

### ActionTimeout


```csharp
public TimeSpan ActionTimeout { get; init; }
```


**Value:** [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan)

<a id="E2E_E2ESessionOptions_Agent_"></a>
<a id="E2E_E2ESessionOptions_Agent"></a>

### Agent


```csharp
public string? Agent { get; init; }
```


The agent a call that names none uses, upstream's `agent` option of a test or run. Unset, it is `default`. An unknown name is `INVALID_ARGUMENT`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_E2ESessionOptions_AgentContext_"></a>
<a id="E2E_E2ESessionOptions_AgentContext"></a>

### AgentContext


```csharp
public string? AgentContext { get; init; }
```


The default agent's upstream `context`: told to every model call, at most [MaxContextBytes](#E2E_E2ESessionOptions_MaxContextBytes) UTF-8 bytes.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_E2ESessionOptions_AgentExecutor_"></a>
<a id="E2E_E2ESessionOptions_AgentExecutor"></a>

### AgentExecutor


```csharp
public IStepExecutor? AgentExecutor { get; init; }
```


The default agent's custom brain, upstream's `executor`. See [Executor](/api/E2E/AgentOptions/#E2E_AgentOptions_Executor).

**Value:** [IStepExecutor](/api/E2E/IStepExecutor/)

<a id="E2E_E2ESessionOptions_AgentSystem_"></a>
<a id="E2E_E2ESessionOptions_AgentSystem"></a>

### AgentSystem


```csharp
public string? AgentSystem { get; init; }
```


The default agent's upstream `system`: text appended to the act rules. Judges never see it.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_E2ESessionOptions_AgentToolFactories_"></a>
<a id="E2E_E2ESessionOptions_AgentToolFactories"></a>

### AgentToolFactories


```csharp
public IReadOnlyDictionary<string, AgentToolFactory>? AgentToolFactories { get; init; }
```


The default agent's tools built from [Services](#E2E_E2ESessionOptions_Services) (upstream's `({ services }) => defineTool(...)` entries of `tools`). See [ToolFactories](/api/E2E/AgentOptions/#E2E_AgentOptions_ToolFactories).

**Value:** [IReadOnlyDictionary&lt;string, AgentToolFactory&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_E2ESessionOptions_AgentTools_"></a>
<a id="E2E_E2ESessionOptions_AgentTools"></a>

### AgentTools


```csharp
public IReadOnlyDictionary<string, AgentTool>? AgentTools { get; init; }
```


The default agent's project tools, offered to the model beside the agent's own. See [Tools](/api/E2E/AgentOptions/#E2E_AgentOptions_Tools).

**Value:** [IReadOnlyDictionary&lt;string, AgentTool&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_E2ESessionOptions_Agents_"></a>
<a id="E2E_E2ESessionOptions_Agents"></a>

### Agents


```csharp
public IReadOnlyDictionary<string, AgentOptions>? Agents { get; init; }
```


Named agents besides the default one, picked per call with the `Agent` option.
Each starts from the built-in defaults, not from the default agent.

**Value:** [IReadOnlyDictionary&lt;string, AgentOptions&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_E2ESessionOptions_AiTrace_"></a>
<a id="E2E_E2ESessionOptions_AiTrace"></a>

### AiTrace


```csharp
public bool AiTrace { get; init; }
```


`E2E_AI_TRACE=1`, the port's counterpart of `--ai-trace`: every model call of the test is recorded in the AI SDK devtools
shape and added to `ai-trace-<process id>.json` next to the results directory (`.e2e` by default) when the session is released.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_E2ESessionOptions_AllPermissions_"></a>
<a id="E2E_E2ESessionOptions_AllPermissions"></a>

### AllPermissions


```csharp
public bool AllPermissions { get; init; }
```


The target's `app.permissions: 'all'`, handed to the engine as [AllPermissions](/api/E2E.Engine/EngineStartOptions/#E2E_Engine_EngineStartOptions_AllPermissions).

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_E2ESessionOptions_AppIdentity_"></a>
<a id="E2E_E2ESessionOptions_AppIdentity"></a>

### AppIdentity


```csharp
public string? AppIdentity { get; init; }
```


The digest of the target app's resolved `identity` and `environment` that the replay cache keys on (upstream's
`SessionIdentity.appIdentity`). Unset, entries key on the `test` environment alone.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_E2ESessionOptions_AppPath_"></a>
<a id="E2E_E2ESessionOptions_AppPath"></a>

### AppPath


```csharp
public string? AppPath { get; init; }
```


The target's `app.appPath`, handed to the engine as [AppPath](/api/E2E.Engine/EngineStartOptions/#E2E_Engine_EngineStartOptions_AppPath).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_E2ESessionOptions_ArtifactStore_"></a>
<a id="E2E_E2ESessionOptions_ArtifactStore"></a>

### ArtifactStore


```csharp
public IArtifactStore? ArtifactStore { get; init; }
```


Where artifacts go besides the results directory (upstream's `artifacts.store`): every artifact the attempt registers, a
download or a video, is handed to the store as it is produced, and the store's reference is recorded as the artifact's `ref`.
Null keeps files local only. The automatic failure screen text and screenshot are not handed over yet.

**Value:** [IArtifactStore](/api/E2E/IArtifactStore/)

<a id="E2E_E2ESessionOptions_AssertionTimeout_"></a>
<a id="E2E_E2ESessionOptions_AssertionTimeout"></a>

### AssertionTimeout


```csharp
public TimeSpan AssertionTimeout { get; init; }
```


**Value:** [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan)

<a id="E2E_E2ESessionOptions_Attempt_"></a>
<a id="E2E_E2ESessionOptions_Attempt"></a>

### Attempt


```csharp
public int Attempt { get; init; }
```


1 is the first try. Later attempts do not replay, and still record verified acts.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_E2ESessionOptions_BaseUrl_"></a>
<a id="E2E_E2ESessionOptions_BaseUrl"></a>

### BaseUrl


```csharp
public string? BaseUrl { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_E2ESessionOptions_BasicAuth_"></a>
<a id="E2E_E2ESessionOptions_BasicAuth"></a>

### BasicAuth


```csharp
public EngineBasicAuth? BasicAuth { get; init; }
```


The target's `app.basicAuth`, handed to the engine as [BasicAuth](/api/E2E.Engine/EngineStartOptions/#E2E_Engine_EngineStartOptions_BasicAuth).

**Value:** [EngineBasicAuth](/api/E2E.Engine/EngineBasicAuth/)

<a id="E2E_E2ESessionOptions_BundleId_"></a>
<a id="E2E_E2ESessionOptions_BundleId"></a>

### BundleId


```csharp
public string? BundleId { get; init; }
```


The target's `app.bundleId`, handed to the engine as [BundleId](/api/E2E.Engine/EngineStartOptions/#E2E_Engine_EngineStartOptions_BundleId).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_E2ESessionOptions_Cache_"></a>
<a id="E2E_E2ESessionOptions_Cache"></a>

### Cache


```csharp
public IStepCache? Cache { get; init; }
```


**Value:** [IStepCache](/api/E2E/IStepCache/)

<a id="E2E_E2ESessionOptions_CacheEnabled_"></a>
<a id="E2E_E2ESessionOptions_CacheEnabled"></a>

### CacheEnabled


```csharp
public bool CacheEnabled { get; init; }
```


**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_E2ESessionOptions_CacheMode_"></a>
<a id="E2E_E2ESessionOptions_CacheMode"></a>

### CacheMode


```csharp
public CacheMode CacheMode { get; init; }
```


[ReadOnly](/api/E2E/CacheMode/#E2E_CacheMode_ReadOnly) replays but never writes or deletes recordings.

**Value:** [CacheMode](/api/E2E/CacheMode/)

<a id="E2E_E2ESessionOptions_CacheStrict_"></a>
<a id="E2E_E2ESessionOptions_CacheStrict"></a>

### CacheStrict


```csharp
public bool CacheStrict { get; init; }
```


When true, an act never calls the model: a recording that no longer matches fails it with `REPLAY_STALE`, so does a
`no-entry` miss while a [FileStepCache](/api/E2E/FileStepCache/) holds a recording of the same step under another key, and a step the cache
does not cover (no recording, a `gap` or `truncated` one, an unreadable store, an executor with the cache off) fails with `REPLAY_MISSING`.
Retries replay too, and the session never writes or deletes a recording, whatever [CacheMode](#E2E_E2ESessionOptions_CacheMode) says.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_E2ESessionOptions_CleanupTimeout_"></a>
<a id="E2E_E2ESessionOptions_CleanupTimeout"></a>

### CleanupTimeout


```csharp
public TimeSpan CleanupTimeout { get; init; }
```


How long the engine may take to shut down on dispose. Upstream `cleanupTimeout`.

**Value:** [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan)

<a id="E2E_E2ESessionOptions_Debug_"></a>
<a id="E2E_E2ESessionOptions_Debug"></a>

### Debug


```csharp
public bool Debug { get; init; }
```


`E2E_DEBUG=1`, the port's counterpart of `--debug`: the session times its phases and the agent's observe, model,
and action phases, writes the table to stderr when it is released, and keeps each agent step's transcript.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_E2ESessionOptions_EngineHandle_"></a>
<a id="E2E_E2ESessionOptions_EngineHandle"></a>

### EngineHandle


```csharp
public EngineHandle? EngineHandle { get; init; }
```


The engine handle the session drives (upstream's `engine` of a target when it is an `EngineHandle`), served as it is: every call crosses the
handle's own hooks. Set this, `Engine` or `Definition`.

**Value:** [EngineHandle](/api/E2E.Engine/EngineHandle/)

<a id="E2E_E2ESessionOptions_IgnoreSnapshots_"></a>
<a id="E2E_E2ESessionOptions_IgnoreSnapshots"></a>

### IgnoreSnapshots


```csharp
public bool IgnoreSnapshots { get; init; }
```


`ignoreSnapshots`: `ToHaveScreenshotAsync` passes without reading the screen or a stored screenshot, and writes nothing, even with
[UpdateSnapshots](#E2E_E2ESessionOptions_UpdateSnapshots).

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_E2ESessionOptions_Judge_"></a>
<a id="E2E_E2ESessionOptions_Judge"></a>

### Judge


```csharp
public IAgentModel? Judge { get; init; }
```


The default agent's judge for `assert`, `waitFor`, and `extract`. Defaults to [Model](#E2E_E2ESessionOptions_Model).

**Value:** [IAgentModel](/api/E2E/IAgentModel/)

<a id="E2E_E2ESessionOptions_JudgmentTimeout_"></a>
<a id="E2E_E2ESessionOptions_JudgmentTimeout"></a>

### JudgmentTimeout


```csharp
public TimeSpan JudgmentTimeout { get; init; }
```


The default agent's `judgmentTimeout`: the deadline of one `assert`, `waitFor`, or `extract`.

**Value:** [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan)

<a id="E2E_E2ESessionOptions_LaunchArgumentValues_"></a>
<a id="E2E_E2ESessionOptions_LaunchArgumentValues"></a>

### LaunchArgumentValues


```csharp
public IReadOnlyDictionary<string, LaunchArgumentValue>? LaunchArgumentValues { get; init; }
```


The target's `app.launchArguments` when declared as an object, handed to the engine as [LaunchArgumentValues](/api/E2E.Engine/EngineStartOptions/#E2E_Engine_EngineStartOptions_LaunchArgumentValues).

**Value:** [IReadOnlyDictionary&lt;string, LaunchArgumentValue&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_E2ESessionOptions_LaunchArguments_"></a>
<a id="E2E_E2ESessionOptions_LaunchArguments"></a>

### LaunchArguments


```csharp
public IReadOnlyList<string>? LaunchArguments { get; init; }
```


The target's `app.launchArguments`, handed to the engine as [LaunchArguments](/api/E2E.Engine/EngineStartOptions/#E2E_Engine_EngineStartOptions_LaunchArguments).

**Value:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_E2ESessionOptions_LaunchTimeout_"></a>
<a id="E2E_E2ESessionOptions_LaunchTimeout"></a>

### LaunchTimeout


```csharp
public TimeSpan LaunchTimeout { get; init; }
```


How long the engine may take to start. Upstream `launchTimeout`.

**Value:** [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan)

<a id="E2E_E2ESessionOptions_LinkBase_"></a>
<a id="E2E_E2ESessionOptions_LinkBase"></a>

### LinkBase


```csharp
public string? LinkBase { get; init; }
```


The target's `app.linkBase`, handed to the engine as [LinkBase](/api/E2E.Engine/EngineStartOptions/#E2E_Engine_EngineStartOptions_LinkBase).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_E2ESessionOptions_MaxContextBytes_"></a>
<a id="E2E_E2ESessionOptions_MaxContextBytes"></a>

### MaxContextBytes


```csharp
public int MaxContextBytes { get; init; }
```


The default agent's `maxContextBytes`. See [MaxContextBytes](/api/E2E/AgentOptions/#E2E_AgentOptions_MaxContextBytes).

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_E2ESessionOptions_MaxInputTokens_"></a>
<a id="E2E_E2ESessionOptions_MaxInputTokens"></a>

### MaxInputTokens


```csharp
public int MaxInputTokens { get; init; }
```


The default agent's `maxInputTokens`. See [MaxInputTokens](/api/E2E/AgentOptions/#E2E_AgentOptions_MaxInputTokens).

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_E2ESessionOptions_MaxModelCalls_"></a>
<a id="E2E_E2ESessionOptions_MaxModelCalls"></a>

### MaxModelCalls


```csharp
public int MaxModelCalls { get; init; }
```


The default agent's model calls per agent call, 1 through 100.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_E2ESessionOptions_MaxObservationBytes_"></a>
<a id="E2E_E2ESessionOptions_MaxObservationBytes"></a>

### MaxObservationBytes


```csharp
public int MaxObservationBytes { get; init; }
```


The default agent's `maxObservationBytes`. See [MaxObservationBytes](/api/E2E/AgentOptions/#E2E_AgentOptions_MaxObservationBytes).

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_E2ESessionOptions_MaxSteps_"></a>
<a id="E2E_E2ESessionOptions_MaxSteps"></a>

### MaxSteps


```csharp
public int MaxSteps { get; init; }
```


Actions one `ActAsync` may take, 1 through 100. [MaxSteps](/api/E2E/ActOptions/#E2E_ActOptions_MaxSteps) can only lower it.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_E2ESessionOptions_Model_"></a>
<a id="E2E_E2ESessionOptions_Model"></a>

### Model


```csharp
public IAgentModel? Model { get; init; }
```


The default agent's model.

**Value:** [IAgentModel](/api/E2E/IAgentModel/)

<a id="E2E_E2ESessionOptions_OnSoftFailure_"></a>
<a id="E2E_E2ESessionOptions_OnSoftFailure"></a>

### OnSoftFailure


```csharp
public Action<TestException>? OnSoftFailure { get; init; }
```


Receives each `expect.soft` failure as it happens. Null keeps them
on the session until [CloseSoftFailures()](/api/E2E/E2ESession/#E2E_E2ESession_CloseSoftFailures).

**Value:** [Action&lt;TestException&gt;](https://learn.microsoft.com/dotnet/api/system.action-1)

<a id="E2E_E2ESessionOptions_Overrides_"></a>
<a id="E2E_E2ESessionOptions_Overrides"></a>

### Overrides


```csharp
public object? Overrides { get; init; }
```


The engine-specific settings of the client this session opens, as upstream's `SessionOptions.overrides`.

**Value:** [object](https://learn.microsoft.com/dotnet/api/system.object)

<a id="E2E_E2ESessionOptions_Permissions_"></a>
<a id="E2E_E2ESessionOptions_Permissions"></a>

### Permissions


```csharp
public IReadOnlyDictionary<string, AppPermissionState>? Permissions { get; init; }
```


The target's `app.permissions`: what the engine grants the app. Upstream's `EngineAppInfo.permissions`.

**Value:** [IReadOnlyDictionary&lt;string, AppPermissionState&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_E2ESessionOptions_ProjectRoot_"></a>
<a id="E2E_E2ESessionOptions_ProjectRoot"></a>

### ProjectRoot


```csharp
public string? ProjectRoot { get; init; }
```


Anchors the files a test names, such as a route's fulfill `Path`. Defaults to the working directory.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_E2ESessionOptions_ProviderOptions_"></a>
<a id="E2E_E2ESessionOptions_ProviderOptions"></a>

### ProviderOptions


```csharp
public IReadOnlyDictionary<string, JsonElement>? ProviderOptions { get; init; }
```


The default agent's provider options, keyed by provider. See [ProviderOptions](/api/E2E/ModelRequest/#E2E_ModelRequest_ProviderOptions).

**Value:** [IReadOnlyDictionary&lt;string, JsonElement&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_E2ESessionOptions_ReplayAppIdentity_"></a>
<a id="E2E_E2ESessionOptions_ReplayAppIdentity"></a>

### ReplayAppIdentity


```csharp
public string? ReplayAppIdentity { get; init; }
```


[AppIdentity](#E2E_E2ESessionOptions_AppIdentity) with the engine's replay profile folded in, which the replay cache keys on (upstream's `replayIdentity`).
Saved storage keys on [AppIdentity](#E2E_E2ESessionOptions_AppIdentity). Unset, entries key on [AppIdentity](#E2E_E2ESessionOptions_AppIdentity).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_E2ESessionOptions_ReplayTimeout_"></a>
<a id="E2E_E2ESessionOptions_ReplayTimeout"></a>

### ReplayTimeout


```csharp
public TimeSpan ReplayTimeout { get; init; }
```


How long a replay waits for each recorded target and for the recorded end state.

**Value:** [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan)

<a id="E2E_E2ESessionOptions_ResultsDirectory_"></a>
<a id="E2E_E2ESessionOptions_ResultsDirectory"></a>

### ResultsDirectory


```csharp
public string? ResultsDirectory { get; init; }
```


Where a failed screenshot comparison puts its diff, actual, and expected images. Defaults to `.e2e/results` under the project root.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_E2ESessionOptions_Services_"></a>
<a id="E2E_E2ESessionOptions_Services"></a>

### Services


```csharp
public ServiceValues Services { get; init; }
```


The values of the config's services for [Services](/api/E2E/TestContext/#E2E_TestContext_Services).

**Value:** [ServiceValues](/api/E2E/ServiceValues/)

<a id="E2E_E2ESessionOptions_StepTimeout_"></a>
<a id="E2E_E2ESessionOptions_StepTimeout"></a>

### StepTimeout


```csharp
public TimeSpan StepTimeout { get; init; }
```


How long one `ActAsync` may run unless [Timeout](/api/E2E/ActOptions/#E2E_ActOptions_Timeout) says otherwise. Judgments use [JudgmentTimeout](#E2E_E2ESessionOptions_JudgmentTimeout).

**Value:** [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan)

<a id="E2E_E2ESessionOptions_TargetName_"></a>
<a id="E2E_E2ESessionOptions_TargetName"></a>

### TargetName


```csharp
public string? TargetName { get; init; }
```


The target's name in a stored screenshot's file name. Defaults to the engine's platform.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_E2ESessionOptions_TestAgentContext_"></a>
<a id="E2E_E2ESessionOptions_TestAgentContext"></a>

### TestAgentContext


```csharp
public string? TestAgentContext { get; init; }
```


Upstream's `agentContext` of a test or group: appended to the context of every agent, after its own.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_E2ESessionOptions_TestFailed_"></a>
<a id="E2E_E2ESessionOptions_TestFailed"></a>

### TestFailed


```csharp
public Func<bool>? TestFailed { get; init; }
```


Reports whether the test has already failed. Once it returns true, a passing check no longer
verifies acts, so a teardown assertion after a failure does not record them.

**Value:** [Func&lt;bool&gt;](https://learn.microsoft.com/dotnet/api/system.func-1)

<a id="E2E_E2ESessionOptions_TestFile_"></a>
<a id="E2E_E2ESessionOptions_TestFile"></a>

### TestFile


```csharp
public string? TestFile { get; init; }
```


The full name of the test's class, which stands for upstream's test file: it joins the title in the result id and leads the
name of the result's directory, so two tests with one title in two classes keep apart. The NUnit and xUnit adapters set it,
and `e2e explore` sets `ExploreFile`. It also makes the session a test, as upstream's
`environment.test` does: every prompt then opens with `Test: <TestTitle>`. Null keeps the title
alone as the identity and adds no title line, as for an `e2e mcp` session, which runs no test.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_E2ESessionOptions_TestTimeout_"></a>
<a id="E2E_E2ESessionOptions_TestTimeout"></a>

### TestTimeout


```csharp
public TimeSpan TestTimeout { get; init; }
```


**Value:** [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan)

<a id="E2E_E2ESessionOptions_TestTitle_"></a>
<a id="E2E_E2ESessionOptions_TestTitle"></a>

### TestTitle


```csharp
public required string TestTitle { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_E2ESessionOptions_Trace_"></a>
<a id="E2E_E2ESessionOptions_Trace"></a>

### Trace


```csharp
public ResolvedRecording Trace { get; init; }
```


Which attempts record a trace. The session only carries the setting; [Attempt](#E2E_E2ESessionOptions_Attempt) says which attempt this is.

**Value:** [ResolvedRecording](/api/E2E/ResolvedRecording/)

<a id="E2E_E2ESessionOptions_UpdateSnapshots_"></a>
<a id="E2E_E2ESessionOptions_UpdateSnapshots"></a>

### UpdateSnapshots


```csharp
public bool UpdateSnapshots { get; init; }
```


`E2E_UPDATE_SNAPSHOTS=1`: `ToHaveScreenshotAsync` writes each stored screenshot it finds missing or
different, and passes.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_E2ESessionOptions_Video_"></a>
<a id="E2E_E2ESessionOptions_Video"></a>

### Video


```csharp
public ResolvedRecording Video { get; init; }
```


Which attempts record a video. The session only carries the setting; [Attempt](#E2E_E2ESessionOptions_Attempt) says which attempt this is.

**Value:** [ResolvedRecording](/api/E2E/ResolvedRecording/)

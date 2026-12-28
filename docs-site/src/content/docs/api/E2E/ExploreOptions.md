---
title: "ExploreOptions"
description: "What ExploreAsync explores, as, and with."
editUrl: false
prev: false
next: false
sidebar:
  label: "ExploreOptions"
  hidden: true
---

<a id="E2E_ExploreOptions"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class ExploreOptions
```


What `ExploreAsync` explores, as, and with.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Explore/Explore.cs)

## Properties

<a id="E2E_ExploreOptions_Agent_"></a>
<a id="E2E_ExploreOptions_Agent"></a>

### Agent


```csharp
public string? Agent { get; init; }
```


The agent (`agents.<name>`) the exploration runs as. Defaults to `default`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_ExploreOptions_Agents_"></a>
<a id="E2E_ExploreOptions_Agents"></a>

### Agents


```csharp
public IReadOnlyDictionary<string, AgentOptions>? Agents { get; init; }
```


Agents given in code, by name, replacing the config's entry of the same name. Upstream's config file is code, so its agents carry
models and tools; `e2e.config.json` names a provider and a model id only, so a model of your own or a project tool is set here.

**Value:** [IReadOnlyDictionary&lt;string, AgentOptions&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_ExploreOptions_AiTrace_"></a>
<a id="E2E_ExploreOptions_AiTrace"></a>

### AiTrace


```csharp
public bool AiTrace { get; init; }
```


Upstream's `--ai-trace`: records every model call to `ai-trace-<process id>.json` next to the results directory
(`.e2e` by default). `E2E_AI_TRACE=1` turns it on too.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_ExploreOptions_ChangedSince_"></a>
<a id="E2E_ExploreOptions_ChangedSince"></a>

### ChangedSince


```csharp
public string? ChangedSince { get; init; }
```


A git ref, such as `origin/main`, to explore the change since: the planner reads what differs from the merge base of the ref and
HEAD, and plans its charters from it. With no [Goal](#E2E_ExploreOptions_Goal), the goal is [DefaultChangeGoal](/api/E2E/Explore/#E2E_Explore_DefaultChangeGoal). An empty ref,
one starting with `-`, or one git cannot measure from is `INVALID_CHANGED_SINCE`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_ExploreOptions_ConfigPath_"></a>
<a id="E2E_ExploreOptions_ConfigPath"></a>

### ConfigPath


```csharp
public string? ConfigPath { get; init; }
```


The config file, instead of the nearest `e2e.config.json` above [Cwd](#E2E_ExploreOptions_Cwd).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_ExploreOptions_Credentials_"></a>
<a id="E2E_ExploreOptions_Credentials"></a>

### Credentials


```csharp
public IReadOnlyDictionary<string, UserCredential>? Credentials { get; init; }
```


The accounts the explorer can sign in with, by name. Each travels into every step as the username and a password secret
named `<name>.password`, which the explorer fills with `type_secret`; the password never reaches a model.
The config's `credentials` are always accounts, as upstream carries them; this adds accounts the config does not declare
(.NET-only: `e2e explore` passes the `E2E_USER_*` pairs of the environment).

**Value:** [IReadOnlyDictionary&lt;string, UserCredential&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_ExploreOptions_Cwd_"></a>
<a id="E2E_ExploreOptions_Cwd"></a>

### Cwd


```csharp
public string? Cwd { get; init; }
```


Where the config is looked for, and the project root when [RawConfig](#E2E_ExploreOptions_RawConfig) is set. Defaults to the working directory.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_ExploreOptions_Debug_"></a>
<a id="E2E_ExploreOptions_Debug"></a>

### Debug


```csharp
public bool Debug { get; init; }
```


Upstream's `--debug`: prints the phase timings and the agent step table to stderr. `E2E_DEBUG=1` turns it on too.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_ExploreOptions_Engine_"></a>
<a id="E2E_ExploreOptions_Engine"></a>

### Engine


```csharp
public IEngine? Engine { get; init; }
```


The in-tree engine to drive, in place of the target's. Without one, a target that declares none runs on its platform's: [Create(WebEngineOptions)](/api/E2E.Engine/WebEngine/#E2E_Engine_WebEngine_Create_E2E_Engine_WebEngineOptions_) for `web`.

**Value:** [IEngine](/api/E2E.Engine/IEngine/)

<a id="E2E_ExploreOptions_EngineDefinition_"></a>
<a id="E2E_ExploreOptions_EngineDefinition"></a>

### EngineDefinition


```csharp
public IEngineDefinition? EngineDefinition { get; init; }
```


The v2 engine to drive, as it is (upstream's `engine` of a target, an `Engine<T>`); an `Engine<T>`
the selected target declares (`WithTarget<T>`) is driven without setting it. Set one of this,
[Engine](#E2E_ExploreOptions_Engine) and [EngineHandle](#E2E_ExploreOptions_EngineHandle). .NET-only name: [Engine](#E2E_ExploreOptions_Engine) is the in-tree engine, and a property cannot be generic.

**Value:** [IEngineDefinition](/api/E2E.Engine/IEngineDefinition/)

<a id="E2E_ExploreOptions_EngineHandle_"></a>
<a id="E2E_ExploreOptions_EngineHandle"></a>

### EngineHandle


```csharp
public EngineHandle? EngineHandle { get; init; }
```


The engine handle to drive, as it is (upstream's `engine` of a target when it is an [EngineHandle](#E2E_ExploreOptions_EngineHandle)).
Set this or [Engine](#E2E_ExploreOptions_Engine).

**Value:** [EngineHandle](/api/E2E.Engine/EngineHandle/)

<a id="E2E_ExploreOptions_Goal_"></a>
<a id="E2E_ExploreOptions_Goal"></a>

### Goal


```csharp
public string? Goal { get; init; }
```


What to explore for. Blank is [DefaultGoal](/api/E2E/Explore/#E2E_Explore_DefaultGoal). At most [MaxGoalChars](/api/E2E/Explore/#E2E_Explore_MaxGoalChars) characters once its secret values are redacted.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_ExploreOptions_Headed_"></a>
<a id="E2E_ExploreOptions_Headed"></a>

### Headed


```csharp
public bool Headed { get; init; }
```


Shows the browser window. Has no effect on an [Engine](#E2E_ExploreOptions_Engine) of your own.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_ExploreOptions_MaxSteps_"></a>
<a id="E2E_ExploreOptions_MaxSteps"></a>

### MaxSteps


```csharp
public int? MaxSteps { get; init; }
```


Exploration steps, [StepBounds](/api/E2E/Explore/#E2E_Explore_StepBounds).

**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_ExploreOptions_Notice_"></a>
<a id="E2E_ExploreOptions_Notice"></a>

### Notice


```csharp
public Action<string>? Notice { get; init; }
```


Notices decided before the run starts: the target and agent chosen, a replaced executor. When null, they reach the run's events
once the run starts, as [NoticeEvent](/api/E2E.Reports/NoticeEvent/)s of the run.

**Value:** [Action&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.action-1)

<a id="E2E_ExploreOptions_OnEvent_"></a>
<a id="E2E_ExploreOptions_OnEvent"></a>

### OnEvent


```csharp
public Action<RunEvent>? OnEvent { get; init; }
```


Receives this exploration's run events as they happen: the run's start, the notices decided before it as notices of the run
(unless [Notice](#E2E_ExploreOptions_Notice) takes them), an [ExploreEvent](/api/E2E.Reports/ExploreEvent/) for each planning decision, step, and finding, the test's
own events, and `run-finished` last. It must not block; a sink that throws is called no more and does not fail the run. A call
that throws (a cancel, or an app or engine that fails to start) sends no `run-finished`. What it prints is yours and is written
as it is, not redacted. Upstream's `onEvent`.

**Value:** [Action&lt;RunEvent&gt;](https://learn.microsoft.com/dotnet/api/system.action-1)

<a id="E2E_ExploreOptions_OnProgress_"></a>
<a id="E2E_ExploreOptions_OnProgress"></a>

### OnProgress


```csharp
public ExploreListener? OnProgress { get; init; }
```


Receives the exploration's progress as it happens. Upstream's `onEvent` sink for the `explore` run events.

**Value:** [ExploreListener](/api/E2E/ExploreListener/)

<a id="E2E_ExploreOptions_Output_"></a>
<a id="E2E_ExploreOptions_Output"></a>

### Output


```csharp
public string? Output { get; init; }
```


The output directory (`--output`), over the config's `output`. Finding screenshots and trace pages are kept in `results/` under it (upstream's `output`).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_ExploreOptions_RawConfig_"></a>
<a id="E2E_ExploreOptions_RawConfig"></a>

### RawConfig


```csharp
public E2EConfig? RawConfig { get; init; }
```


A config value instead of a discovered file, for a host that builds one in code. [Cwd](#E2E_ExploreOptions_Cwd) is the project root then.

**Value:** [E2EConfig](/api/E2E/E2EConfig/)

<a id="E2E_ExploreOptions_Session_"></a>
<a id="E2E_ExploreOptions_Session"></a>

### Session


```csharp
public string? Session { get; init; }
```


The name of a session already restored into the app, which the exploration starts signed in with, as upstream's `session`:
the planner and the explorer are told not to sign in again, and the planner does not offer the other-account lens. The port has
no setup runner here, so unlike upstream the option does not run the setup or restore the state itself; the host that passes an
[Engine](#E2E_ExploreOptions_Engine) has done both.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_ExploreOptions_Target_"></a>
<a id="E2E_ExploreOptions_Target"></a>

### Target


```csharp
public string? Target { get; init; }
```


The target to explore. The config declares one; a name that is not it is `UNKNOWN_TARGET`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_ExploreOptions_Timeout_"></a>
<a id="E2E_ExploreOptions_Timeout"></a>

### Timeout


```csharp
public TimeSpan? Timeout { get; init; }
```


The run's wall clock, [TimeoutBounds](/api/E2E/Explore/#E2E_Explore_TimeoutBounds).

**Value:** [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan)

<a id="E2E_ExploreOptions_Trace_"></a>
<a id="E2E_ExploreOptions_Trace"></a>

### Trace


```csharp
public RecordingMode? Trace { get; init; }
```


Which attempts keep a trace page, upstream's `--trace [mode]`; over the target's and the config's `trace`. The exploration is
one attempt, so a retry mode keeps none. Defaults to the target's mode, `retain-on-failure` unless the config says otherwise.
An exploration's own verdict, the issues its findings tell, gets no page.

**Value:** `RecordingMode?`

<a id="E2E_ExploreOptions_Video_"></a>
<a id="E2E_ExploreOptions_Video"></a>

### Video


```csharp
public RecordingMode? Video { get; init; }
```


Which attempts record a video, upstream's `--video [mode]`; over the target's and the config's `video`. The exploration is
one attempt, so a retry mode records none. Defaults to the target's mode, `off` unless the config says otherwise.

**Value:** `RecordingMode?`

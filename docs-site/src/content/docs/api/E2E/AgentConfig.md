---
title: "AgentConfig"
description: "One entry of agents. Upstream model and judge are AI SDK instances; here they are model ids for Provider, which share BaseUrl and ApiKeyEnv. Each entry start..."
editUrl: false
prev: false
next: false
sidebar:
  label: "AgentConfig"
  hidden: true
---

<a id="E2E_AgentConfig"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class AgentConfig
```


One entry of `agents`. Upstream `model` and `judge` are AI SDK instances; here they are model ids
for [Provider](#E2E_AgentConfig_Provider), which share [BaseUrl](#E2E_AgentConfig_BaseUrl) and [ApiKeyEnv](#E2E_AgentConfig_ApiKeyEnv).
Each entry starts from the defaults; none inherits another's values.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Config/E2EConfig.cs)

## Fields

<a id="E2E_AgentConfig_DefaultProvider"></a>

### DefaultProvider


```csharp
public const string DefaultProvider = "openai"
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Properties

<a id="E2E_AgentConfig_ApiKeyEnv_"></a>
<a id="E2E_AgentConfig_ApiKeyEnv"></a>

### ApiKeyEnv


```csharp
public string? ApiKeyEnv { get; init; }
```


The environment variable holding the key. Unset, the one the provider reads, such as `ANTHROPIC_API_KEY`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_AgentConfig_BaseUrl_"></a>
<a id="E2E_AgentConfig_BaseUrl"></a>

### BaseUrl


```csharp
public string? BaseUrl { get; init; }
```


The API root. Unset, the provider's own; for `azure` it is built from `AZURE_RESOURCE_NAME`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_AgentConfig_Context_"></a>
<a id="E2E_AgentConfig_Context"></a>

### Context


```csharp
public string? Context { get; init; }
```


Project context told to every model call, at most [MaxContextBytes](#E2E_AgentConfig_MaxContextBytes) UTF-8 bytes.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_AgentConfig_Executor_"></a>
<a id="E2E_AgentConfig_Executor"></a>

### Executor


```csharp
public IStepExecutor? Executor { get; }
```


The executor `WithExecutor` gave, else the preset [ExecutorPreset](#E2E_AgentConfig_ExecutorPreset) names, or null for the built-in agent.
Throws `INVALID_CONFIG` for a preset that is unknown or whose package is not referenced.

**Value:** [IStepExecutor](/api/E2E/IStepExecutor/)

<a id="E2E_AgentConfig_ExecutorPreset_"></a>
<a id="E2E_AgentConfig_ExecutorPreset"></a>

### ExecutorPreset


```csharp
public string? ExecutorPreset { get; init; }
```


The coding agent the config file names as `executor`: `claude-code` or `codex` (upstream's `claudeCode()` and
`codex()`, which `e2e init --gateway claude-code|codex` writes). .NET-only: a JSON file holds no code, so it names the preset
and `E2E.Acp` builds it. Null for the built-in agent.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_AgentConfig_Judge_"></a>
<a id="E2E_AgentConfig_Judge"></a>

### Judge


```csharp
public string? Judge { get; init; }
```


The model id that judges `assert`, `waitFor`, and `extract`. Unset, the judge is [Model](#E2E_AgentConfig_Model).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_AgentConfig_JudgmentTimeout_"></a>
<a id="E2E_AgentConfig_JudgmentTimeout"></a>

### JudgmentTimeout


```csharp
public TimeSpan JudgmentTimeout { get; init; }
```


**Value:** [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan)

<a id="E2E_AgentConfig_MaxContextBytes_"></a>
<a id="E2E_AgentConfig_MaxContextBytes"></a>

### MaxContextBytes


```csharp
public int MaxContextBytes { get; init; }
```


1024 through 65536. See [MaxContextBytes](/api/E2E/AgentOptions/#E2E_AgentOptions_MaxContextBytes).

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_AgentConfig_MaxInputTokens_"></a>
<a id="E2E_AgentConfig_MaxInputTokens"></a>

### MaxInputTokens


```csharp
public int MaxInputTokens { get; init; }
```


1 through 1000000. See [MaxInputTokens](/api/E2E/AgentOptions/#E2E_AgentOptions_MaxInputTokens).

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_AgentConfig_MaxModelCalls_"></a>
<a id="E2E_AgentConfig_MaxModelCalls"></a>

### MaxModelCalls


```csharp
public int? MaxModelCalls { get; init; }
```


1 through 100. Null when the entry leaves it out: [MaxModelCalls](/api/E2E/E2EDefaults/#E2E_E2EDefaults_MaxModelCalls) applies, and `Explore` sets its own.

**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_AgentConfig_MaxObservationBytes_"></a>
<a id="E2E_AgentConfig_MaxObservationBytes"></a>

### MaxObservationBytes


```csharp
public int MaxObservationBytes { get; init; }
```


1024 through 16777216. See [MaxObservationBytes](/api/E2E/AgentOptions/#E2E_AgentOptions_MaxObservationBytes).

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_AgentConfig_MaxSteps_"></a>
<a id="E2E_AgentConfig_MaxSteps"></a>

### MaxSteps


```csharp
public int? MaxSteps { get; init; }
```


1 through 100. Null when the entry leaves it out: [MaxSteps](/api/E2E/E2EDefaults/#E2E_E2EDefaults_MaxSteps) applies, and `Explore` sets its own.

**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_AgentConfig_Model_"></a>
<a id="E2E_AgentConfig_Model"></a>

### Model


```csharp
public string? Model { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_AgentConfig_Provider_"></a>
<a id="E2E_AgentConfig_Provider"></a>

### Provider


```csharp
public string Provider { get; init; }
```


Who serves [Model](#E2E_AgentConfig_Model) and [Judge](#E2E_AgentConfig_Judge). One of [Providers](#E2E_AgentConfig_Providers); `openai` by default.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_AgentConfig_ProviderOptions_"></a>
<a id="E2E_AgentConfig_ProviderOptions"></a>

### ProviderOptions


```csharp
public IReadOnlyDictionary<string, JsonElement>? ProviderOptions { get; init; }
```


Provider options by provider. Each client adds the entry under its own key to its request body.

**Value:** [IReadOnlyDictionary&lt;string, JsonElement&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_AgentConfig_Providers_"></a>
<a id="E2E_AgentConfig_Providers"></a>

### Providers


```csharp
public static IReadOnlyList<string> Providers { get; }
```


The `provider` values: API keys (`openai`, `openai-responses`, `azure`, `anthropic`,
`google`, `bedrock`, `xai`, `openrouter`, `gateway`, `openai-compatible`) and
subscription logins (`chatgpt`, `copilot`, `grok`, `opencode-console`).

**Value:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_AgentConfig_System_"></a>
<a id="E2E_AgentConfig_System"></a>

### System


```csharp
public string? System { get; init; }
```


Text appended to the act rules. Judges never see it.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_AgentConfig_ToolFactories_"></a>
<a id="E2E_AgentConfig_ToolFactories"></a>

### ToolFactories


```csharp
public IReadOnlyDictionary<string, AgentToolFactory>? ToolFactories { get; }
```


The tool factories `WithToolFactories` gave, or null. The config file cannot hold one: a factory is code.

**Value:** [IReadOnlyDictionary&lt;string, AgentToolFactory&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_AgentConfig_Tools_"></a>
<a id="E2E_AgentConfig_Tools"></a>

### Tools


```csharp
public IReadOnlyDictionary<string, AgentTool>? Tools { get; init; }
```


The project tools `tools` declares, each a command (.NET-only: upstream's config holds `defineTool` calls, and a JSON file has no code). Null when the entry declares none.

**Value:** [IReadOnlyDictionary&lt;string, AgentTool&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

## Methods

<a id="E2E_AgentConfig_CreateJudge_"></a>
<a id="E2E_AgentConfig_CreateJudge"></a>

### CreateJudge()


```csharp
public IAgentModel? CreateJudge()
```


The model for [Judge](#E2E_AgentConfig_Judge), or null when no judge is set. A judge instance `WithModel` gave wins.

**Returns:** [IAgentModel](/api/E2E/IAgentModel/)

<a id="E2E_AgentConfig_CreateModel_"></a>
<a id="E2E_AgentConfig_CreateModel"></a>

### CreateModel()


```csharp
public IAgentModel? CreateModel()
```


The model for [Model](#E2E_AgentConfig_Model), or null when no model is set. A model instance `WithModel` gave wins.

**Returns:** [IAgentModel](/api/E2E/IAgentModel/)

<a id="E2E_AgentConfig_CreateOptions_"></a>
<a id="E2E_AgentConfig_CreateOptions"></a>

### CreateOptions()


```csharp
public AgentOptions CreateOptions()
```


The [AgentOptions](/api/E2E/AgentOptions/) this entry describes, with its models created.

**Returns:** [AgentOptions](/api/E2E/AgentOptions/)

<a id="E2E_AgentConfig_WithExecutor_"></a>
<a id="E2E_AgentConfig_WithExecutor_E2E_IStepExecutor_"></a>

### WithExecutor(IStepExecutor)


```csharp
public AgentConfig WithExecutor(IStepExecutor executor)
```


This entry with its executor given (`LaunchOptions.Agents` takes [AgentOptions](/api/E2E/AgentOptions/), so call `CreateOptions()` on the result): a program's executor is code, so `launch()` takes it here, as
`WithExecutor` sets it on a config. .NET-only, for the same reason.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `executor` | [IStepExecutor](/api/E2E/IStepExecutor/) |  |

**Returns:** [AgentConfig](./)

<a id="E2E_AgentConfig_WithModel_"></a>
<a id="E2E_AgentConfig_WithModel_E2E_IAgentModel_E2E_IAgentModel_"></a>

### WithModel(IAgentModel, IAgentModel?)


```csharp
public AgentConfig WithModel(IAgentModel model, IAgentModel? judge = null)
```


This entry with its model and judge given as instances instead of provider and id: a program's model is code, so
`launch()` takes it here, as `WithModel` sets it on a config. `LaunchOptions.Agents` holds [AgentOptions](/api/E2E/AgentOptions/),
not [AgentConfig](./): call `CreateOptions()` on the result, or build the [AgentOptions](/api/E2E/AgentOptions/) directly. .NET-only: upstream's
`agents` entry takes a model instance or an id alike.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `model` | [IAgentModel](/api/E2E/IAgentModel/) |  |
| `judge` | [IAgentModel](/api/E2E/IAgentModel/) |  |

**Returns:** [AgentConfig](./)

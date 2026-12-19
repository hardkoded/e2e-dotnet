---
title: "E2EConfig"
description: "The resolved e2e.config.json. The JSON shape follows upstream e2e.config.ts: targets[].app.url, named agents, top-level timeouts in milliseconds, retries, ca..."
editUrl: false
prev: false
next: false
sidebar:
  label: "E2EConfig"
  hidden: true
---

<a id="E2E_E2EConfig"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class E2EConfig
```


The resolved `e2e.config.json`. The JSON shape follows upstream `e2e.config.ts`:
`targets[].app.url`, named `agents`, top-level timeouts in milliseconds,
`retries`, `cache`, `secrets`, and `reporters` (type names, .NET-only). Unknown keys fail with
`INVALID_CONFIG`. `E2ETest` finds and applies this file; a fixture can
still override each value. There is no default model.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Config/E2EConfig.cs)

## Fields

<a id="E2E_E2EConfig_FileName"></a>

### FileName


```csharp
public const string FileName = "e2e.config.json"
```


The file name `Find` looks for.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Properties

<a id="E2E_E2EConfig_ActionTimeout_"></a>
<a id="E2E_E2EConfig_ActionTimeout"></a>

### ActionTimeout


```csharp
public TimeSpan ActionTimeout { get; }
```


**Value:** [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan)

<a id="E2E_E2EConfig_Agent_"></a>
<a id="E2E_E2EConfig_Agent"></a>

### Agent


```csharp
public AgentConfig Agent { get; }
```


The first of [AgentNames](#E2E_E2EConfig_AgentNames), `default` unless `--agent` picked another: the run's agent where exactly one is wanted. It always exists; its model may be null.

**Value:** [AgentConfig](/api/E2E/AgentConfig/)

<a id="E2E_E2EConfig_AgentNames_"></a>
<a id="E2E_E2EConfig_AgentNames"></a>

### AgentNames


```csharp
public IReadOnlyList<string> AgentNames { get; }
```


The agents unpinned tests run as (upstream's `agentNames`): `default`, or the names `--agent` gave, in order and
deduplicated. Never empty.

**Value:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_E2EConfig_Agents_"></a>
<a id="E2E_E2EConfig_Agents"></a>

### Agents


```csharp
public IReadOnlyDictionary<string, AgentConfig> Agents { get; }
```


**Value:** [IReadOnlyDictionary&lt;string, AgentConfig&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_E2EConfig_ArtifactStore_"></a>
<a id="E2E_E2EConfig_ArtifactStore"></a>

### ArtifactStore


```csharp
public IArtifactStore? ArtifactStore { get; }
```


Where artifacts go, over the files under the results directory (upstream's `artifacts.store`, `ResolvedConfig.artifactStore`).
None by default. A store is code, so the config file cannot name one: [WithArtifactStore(IArtifactStore)](#E2E_E2EConfig_WithArtifactStore_E2E_IArtifactStore_) sets it.

**Value:** [IArtifactStore](/api/E2E/IArtifactStore/)

<a id="E2E_E2EConfig_AssertionTimeout_"></a>
<a id="E2E_E2EConfig_AssertionTimeout"></a>

### AssertionTimeout


```csharp
public TimeSpan AssertionTimeout { get; }
```


The default `expect` deadline, 5 s by default: upstream's `expect.timeout`, or its older spelling
`assertionTimeout`. Setting both is `INVALID_CONFIG`.

**Value:** [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan)

<a id="E2E_E2EConfig_Cache_"></a>
<a id="E2E_E2EConfig_Cache"></a>

### Cache


```csharp
public CacheConfig Cache { get; }
```


**Value:** [CacheConfig](/api/E2E/CacheConfig/)

<a id="E2E_E2EConfig_Ci_"></a>
<a id="E2E_E2EConfig_Ci"></a>

### Ci


```csharp
public bool Ci { get; }
```


True when the `CI` environment variable is set to a true value.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_E2EConfig_CleanupTimeout_"></a>
<a id="E2E_E2EConfig_CleanupTimeout"></a>

### CleanupTimeout


```csharp
public TimeSpan CleanupTimeout { get; }
```


Engine shutdown timeout. Upstream `cleanupTimeout`, 30 s by default.

**Value:** [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan)

<a id="E2E_E2EConfig_ConfigPath_"></a>
<a id="E2E_E2EConfig_ConfigPath"></a>

### ConfigPath


```csharp
public string? ConfigPath { get; }
```


The file this config was read from, or null for the defaults.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_E2EConfig_Credentials_"></a>
<a id="E2E_E2EConfig_Credentials"></a>

### Credentials


```csharp
public IReadOnlyDictionary<string, ResolvedCredential> Credentials { get; }
```


The `credentials` entries by name, each with its password as the secret `<name>.password` (upstream's `ResolvedConfig.credentials`).

**Value:** [IReadOnlyDictionary&lt;string, ResolvedCredential&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_E2EConfig_FailOnAppError_"></a>
<a id="E2E_E2EConfig_FailOnAppError"></a>

### FailOnAppError


```csharp
public bool FailOnAppError { get; }
```


Upstream `failOnAppError`: fails a test with `APP_ERROR` when the app threw an error nothing caught during it and the test passed
otherwise; false by default. A target's `failOnAppError` wins over it, and a test's or a group's own over both. It stays out of
`ComputeConfigDigest`; the `--since-last-run` record mixes in which targets have it on, so turning it on or
off runs the tests again.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_E2EConfig_FailOnSkippedFailure_"></a>
<a id="E2E_E2EConfig_FailOnSkippedFailure"></a>

### FailOnSkippedFailure


```csharp
public bool FailOnSkippedFailure { get; }
```


Upstream `failOnSkippedFailure`, false by default. Recorded and validated only: the port has no runner, so nothing reads it
(upstream's runner decides the exit code from it). It stays out of `ComputeConfigDigest`.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_E2EConfig_IgnoreSnapshots_"></a>
<a id="E2E_E2EConfig_IgnoreSnapshots"></a>

### IgnoreSnapshots


```csharp
public bool IgnoreSnapshots { get; }
```


Upstream `ignoreSnapshots` (`ResolvedConfig.ignoreSnapshots`): every `ToHaveScreenshotAsync` passes without reading the screen or a
stored screenshot, and writes nothing, `E2E_UPDATE_SNAPSHOTS=1` too. False by default; `E2E_IGNORE_SNAPSHOTS=1` (upstream's
`--ignore-snapshots`) or `IgnoreSnapshots` turns it on for one run over the config. It stays out of
`ComputeConfigDigest`, since skipping a comparison never changes what a step records.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_E2EConfig_LaunchTimeout_"></a>
<a id="E2E_E2EConfig_LaunchTimeout"></a>

### LaunchTimeout


```csharp
public TimeSpan LaunchTimeout { get; }
```


Engine start timeout. Upstream `launchTimeout`, 60 s by default.

**Value:** [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan)

<a id="E2E_E2EConfig_MaxDuration_"></a>
<a id="E2E_E2EConfig_MaxDuration"></a>

### MaxDuration


```csharp
public TimeSpan? MaxDuration { get; }
```


Upstream `maxDuration`: the run's duration limit, unset by default. Recorded and validated only: the port has no runner to stop
(the test framework owns the run). It stays out of `ComputeConfigDigest`.

**Value:** [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan)

<a id="E2E_E2EConfig_Output_"></a>
<a id="E2E_E2EConfig_Output"></a>

### Output


```csharp
public string Output { get; }
```


The absolute directory the runs write their results to: `output`, else `<ProjectRoot>/.e2e`. Results go to
`results/` under it, the session stores to `sessions/`, and an `e2e mcp` recording to `videos/`. Upstream's
`ResolvedConfig.output`. It is checked when read, not when the config loads, so `--output` can replace a configured value
that is refused (upstream checks only the one that is used). Throws `INVALID_CONFIG` for a directory the run cannot own.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_E2EConfig_ProjectRoot_"></a>
<a id="E2E_E2EConfig_ProjectRoot"></a>

### ProjectRoot


```csharp
public string ProjectRoot { get; }
```


The config file's directory. Relative paths such as `cache.dir` resolve against it.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_E2EConfig_Retries_"></a>
<a id="E2E_E2EConfig_Retries"></a>

### Retries


```csharp
public int Retries { get; }
```


0 to 10. Defaults to 1 in CI and 0 elsewhere. NUnit retries still come from `[Retry]`.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_E2EConfig_Secrets_"></a>
<a id="E2E_E2EConfig_Secrets"></a>

### Secrets


```csharp
public Secrets Secrets { get; }
```


**Value:** [Secrets](/api/E2E/Secrets/)

<a id="E2E_E2EConfig_Services_"></a>
<a id="E2E_E2EConfig_Services"></a>

### Services


```csharp
public IReadOnlyDictionary<string, Service> Services { get; }
```


The services the run starts, in key order (upstream's `E2EConfig.services`, `run-types.ts`), each defined with
`DefineService<T>`. They start before the app commands and stop in reverse after them, one instance shared by
every test.

**Value:** [IReadOnlyDictionary&lt;string, Service&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_E2EConfig_SnapshotPathTemplate_"></a>
<a id="E2E_E2EConfig_SnapshotPathTemplate"></a>

### SnapshotPathTemplate


```csharp
public string SnapshotPathTemplate { get; }
```


Where `ToHaveScreenshotAsync` keeps a stored screenshot, from the project root: `snapshotPathTemplate`, else beside the test file.
Upstream's `ResolvedConfig.snapshotPathTemplate`. Tokens: `{testFilePath}`, `{testFileDir}`, `{testFileName}`,
`{arg}`, `{target}`, `{platform}`, and `{ext}`. Throws `INVALID_CONFIG` for a template it refuses, when the config loads.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_E2EConfig_Target_"></a>
<a id="E2E_E2EConfig_Target"></a>

### Target


```csharp
public TargetConfig Target { get; }
```


The target the run is on: the one `E2E_TARGET` names (the port's counterpart of `e2e run --target`, one name), else the only
one the config declares. .NET-only: a fixture, a host, or a command with no target of its own reads it. With several
targets and no `E2E_TARGET` it throws `TARGET_REQUIRED` (upstream's `selectTarget`): set `E2E_TARGET` or name one from [Targets](#E2E_E2EConfig_Targets).

**Value:** [TargetConfig](/api/E2E/TargetConfig/)

<a id="E2E_E2EConfig_Targets_"></a>
<a id="E2E_E2EConfig_Targets"></a>

### Targets


```csharp
public IReadOnlyList<TargetConfig> Targets { get; }
```


**Value:** [IReadOnlyList&lt;TargetConfig&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_E2EConfig_TestAssembly_"></a>
<a id="E2E_E2EConfig_TestAssembly"></a>

### TestAssembly


```csharp
public string? TestAssembly { get; }
```


The absolute path of the test assembly `e2e mcp` runs a test from (`open_session {test}`), or null. .NET-only: upstream
collects tests from its `tests` globs. The config's `testAssembly` is relative to the config's directory.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_E2EConfig_Timeout_"></a>
<a id="E2E_E2EConfig_Timeout"></a>

### Timeout


```csharp
public TimeSpan Timeout { get; }
```


Whole-test timeout. Upstream `timeout`, 120 s by default.

**Value:** [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan)

<a id="E2E_E2EConfig_ToPass_"></a>
<a id="E2E_E2EConfig_ToPass"></a>

### ToPass


```csharp
public PassOptions ToPass { get; }
```


Upstream's `toPass` defaults (its older spelling, or `expect.toPass`; setting both is `INVALID_CONFIG`): the
default timeout (zero, so only the test's deadline applies) and pauses of `ToPassAsync`.

**Value:** [PassOptions](/api/E2E/PassOptions/)

## Methods

<a id="E2E_E2EConfig_Default_"></a>
<a id="E2E_E2EConfig_Default_System_String_System_Func_System_String_System_String__"></a>

### `Default(string, Func<string, string?>?)`


```csharp
public static E2EConfig Default(string projectRoot, Func<string, string?>? environment = null)
```


The config with no file: upstream defaults, a `web` target with no URL, and no model.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `projectRoot` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `environment` | [Func&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.func-2) |  |

**Returns:** [E2EConfig](./)

<a id="E2E_E2EConfig_Discover_"></a>
<a id="E2E_E2EConfig_Discover_System_Func_System_String_System_String__"></a>

### `Discover(Func<string, string?>?)`


```csharp
public static E2EConfig Discover(Func<string, string?>? environment = null)
```


Loads the nearest [FileName](#E2E_E2EConfig_FileName) above the test assembly directory, then
above the working directory. Without one, returns `Default` for the working directory.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `environment` | [Func&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.func-2) |  |

**Returns:** [E2EConfig](./)

<a id="E2E_E2EConfig_Find_"></a>
<a id="E2E_E2EConfig_Find_System_String___"></a>

### Find(params string[])


```csharp
public static string? Find(params string[] startDirectories)
```


The nearest [FileName](#E2E_E2EConfig_FileName) in each start directory or one of its parents,
tried in order, or null. A directory with a `.git` entry is the repository root: the search
looks for the file there and goes no higher.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `startDirectories` | [string\[\]](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_E2EConfig_IsCi_"></a>
<a id="E2E_E2EConfig_IsCi_System_Func_System_String_System_String__"></a>

### `IsCi(Func<string, string?>?)`


```csharp
public static bool IsCi(Func<string, string?>? environment = null)
```


True when `CI` is set to anything but empty, `0`, or `false`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `environment` | [Func&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.func-2) |  |

**Returns:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_E2EConfig_Load_"></a>
<a id="E2E_E2EConfig_Load_System_String_System_Func_System_String_System_String__"></a>

### `Load(string, Func<string, string?>?)`


```csharp
public static E2EConfig Load(string path, Func<string, string?>? environment = null)
```


Reads and validates a config file. Throws [ConfigurationException](/api/E2E/ConfigurationException/) with `INVALID_CONFIG`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `path` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `environment` | [Func&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.func-2) |  |

**Returns:** [E2EConfig](./)

<a id="E2E_E2EConfig_Parse_"></a>
<a id="E2E_E2EConfig_Parse_System_String_System_String_System_Func_System_String_System_String__"></a>

### `Parse(string, string, Func<string, string?>?)`


```csharp
public static E2EConfig Parse(string json, string projectRoot, Func<string, string?>? environment = null)
```


Validates config JSON. `projectRoot` anchors relative paths.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `json` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `projectRoot` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `environment` | [Func&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.func-2) |  |

**Returns:** [E2EConfig](./)

<a id="E2E_E2EConfig_WithArtifactStore_"></a>
<a id="E2E_E2EConfig_WithArtifactStore_E2E_IArtifactStore_"></a>

### WithArtifactStore(IArtifactStore)


```csharp
public E2EConfig WithArtifactStore(IArtifactStore store)
```


A copy of the config whose artifacts go to `store` as well (upstream's `artifacts.store`). .NET-only: the config
file cannot name a store, so code sets it.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `store` | [IArtifactStore](/api/E2E/IArtifactStore/) |  |

**Returns:** [E2EConfig](./)

<a id="E2E_E2EConfig_WithCacheStore_"></a>
<a id="E2E_E2EConfig_WithCacheStore_E2E_IStepCache_"></a>

### WithCacheStore(IStepCache)


```csharp
public E2EConfig WithCacheStore(IStepCache store)
```


A copy of the config whose replay cache is `store` (upstream's `cache.store`), over the file store at
`Cache.Directory`. .NET-only: the config file cannot name a store, so code sets it. Like upstream, a store ends the
`E2E_CACHE_DIR` override (a store has no directory), and CI does not turn an unset mode into [ReadOnly](/api/E2E/CacheMode/#E2E_CacheMode_ReadOnly):
the store states its own trust.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `store` | [IStepCache](/api/E2E/IStepCache/) |  |

**Returns:** [E2EConfig](./)

<a id="E2E_E2EConfig_WithCommandEnv_"></a>
<a id="E2E_E2EConfig_WithCommandEnv_System_String_E2E_CommandEnv_"></a>

### WithCommandEnv(string, CommandEnv)


```csharp
public E2EConfig WithCommandEnv(string target, CommandEnv env)
```


A copy of the config whose target `target` starts its app command with the variables `env` returns
(upstream's `app.command.env` as a function of the services). .NET-only: the config file cannot hold a function. The run calls
it once, after the services start and before any app command starts (one function given to several targets is called once for all of them), and checks what it returns like an `env` object, with
`{port}` expanded. Targets whose commands match and whose functions return the same variables share one process. Throws
`INVALID_CONFIG` for a target that is not in the config, one with no `app.command`, or one whose command already sets an
`env` object.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `target` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `env` | [CommandEnv](/api/E2E/CommandEnv/) |  |

**Returns:** [E2EConfig](./)

<a id="E2E_E2EConfig_WithCredential_"></a>
<a id="E2E_E2EConfig_WithCredential_System_String_System_String_E2E_SecretProvider_"></a>

### WithCredential(string, string?, SecretProvider)


```csharp
public E2EConfig WithCredential(string name, string? username, SecretProvider password)
```


A copy of the config with the `credentials` entry `name` whose password `password` computes on
every fill (upstream's `credentials: { name: { username, password: () => string | Promise<string> } }`,
`CredentialConfig`; only the password may be a provider). .NET-only: the config file cannot hold a function. It replaces a file entry
of the same name. `E2E_USER_<NAME>_USERNAME` and `E2E_USER_<NAME>_PASSWORD` still win. A null
`username` leaves it to `E2E_USER_<NAME>_USERNAME`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `name` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `username` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `password` | [SecretProvider](/api/E2E/SecretProvider/) |  |

**Returns:** [E2EConfig](./)

<a id="E2E_E2EConfig_WithExecutor_"></a>
<a id="E2E_E2EConfig_WithExecutor_E2E_IStepExecutor_System_String_"></a>

### WithExecutor(IStepExecutor, string?)


```csharp
public E2EConfig WithExecutor(IStepExecutor executor, string? agent = null)
```


A copy of the config whose agent `agent` (the run's agent when null) runs `executor`, in place of the
built-in agent (upstream's `agents.default.executor`, such as `decisionExecutor(...)`). .NET-only: the config file cannot hold an
executor (it is code, so `agents.*.executor` is refused there), so code sets it, as it sets `WithModel`. Throws
`INVALID_CONFIG` for an executor with no name, or for an entry that sets `system` or `tools` beside it, as
[Executor](/api/E2E/AgentOptions/#E2E_AgentOptions_Executor) does.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `executor` | [IStepExecutor](/api/E2E/IStepExecutor/) |  |
| `agent` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [E2EConfig](./)

<a id="E2E_E2EConfig_WithModel_"></a>
<a id="E2E_E2EConfig_WithModel_E2E_IAgentModel_E2E_IAgentModel_"></a>

### WithModel(IAgentModel, IAgentModel?)


```csharp
public E2EConfig WithModel(IAgentModel model, IAgentModel? judge = null)
```


A copy of the config whose [Agent](#E2E_E2EConfig_Agent) runs on `model`, and judges with `judge` (the model
when null), in place of the entry's `model` and `judge` ids. Upstream's `agents.default.model` takes an AI SDK instance;
here the config file holds only ids, so code sets the instance, as it sets [WithCacheStore(IStepCache)](#E2E_E2EConfig_WithCacheStore_E2E_IStepCache_) (.NET-only).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `model` | [IAgentModel](/api/E2E/IAgentModel/) |  |
| `judge` | [IAgentModel](/api/E2E/IAgentModel/) |  |

**Returns:** [E2EConfig](./)

<a id="E2E_E2EConfig_WithReporter_"></a>
<a id="E2E_E2EConfig_WithReporter_E2E_Reports_Reporter_"></a>

### WithReporter(Reporter)


```csharp
public E2EConfig WithReporter(Reporter reporter)
```


A copy of the config that also runs a reporter built in code (upstream's reporter object in `reporters`, `customReporters`). A live
reporter is code, which the config file cannot hold: the ones the file names by type come first, then these, in call order. Throws
`INVALID_CONFIG` for a reporter with no name.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `reporter` | [Reporter](/api/E2E.Reports/Reporter/) |  |

**Returns:** [E2EConfig](./)

<a id="E2E_E2EConfig_WithSecretProvider_"></a>
<a id="E2E_E2EConfig_WithSecretProvider_System_String_E2E_SecretProvider_"></a>

### WithSecretProvider(string, SecretProvider)


```csharp
public E2EConfig WithSecretProvider(string name, SecretProvider provider)
```


A copy of the config with the `secrets` entry `name` computed by `provider` on every fill, in place
of a value baked at load (upstream's `secrets: { name: () => string | Promise<string> }`, `SecretConfig`). .NET-only: the
config file cannot hold a function, so code sets it, as it sets [WithCacheStore(IStepCache)](#E2E_E2EConfig_WithCacheStore_E2E_IStepCache_). It replaces a file entry of the same name.
`E2E_SECRET_<NAME>` still wins, as it does over a file value, and then the secret is that static value. The provider's value
must be a string of at least six code points when it is asked for: a shorter one fails the fill.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `name` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `provider` | [SecretProvider](/api/E2E/SecretProvider/) |  |

**Returns:** [E2EConfig](./)

<a id="E2E_E2EConfig_WithService_"></a>
<a id="E2E_E2EConfig_WithService_System_String_E2E_Service_"></a>

### WithService(string, Service?)


```csharp
public E2EConfig WithService(string name, Service? service)
```


A copy of the config that also starts `service` as `name` (upstream's `services: { name: service }`).
.NET-only: the config file cannot hold a service, which is code, so code sets it, as it sets [WithCacheStore(IStepCache)](#E2E_E2EConfig_WithCacheStore_E2E_IStepCache_). A name
that is already set keeps its place in the key order and takes the new service. A null service starts nothing, like an
`undefined` entry upstream.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `name` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `service` | [Service](/api/E2E/Service/) |  |

**Returns:** [E2EConfig](./)

<a id="E2E_E2EConfig_WithTarget_"></a>
<a id="E2E_E2EConfig_WithTarget_System_String_E2E_Engine_EngineHandle_"></a>

### WithTarget(string, EngineHandle)


```csharp
public E2EConfig WithTarget(string name, EngineHandle engine)
```


A copy of the config whose target `name` runs the engine handle, in place of the target of the same name (which keeps its app, trace, and
video) or after the others when none has it (upstream's `engine` of a target, `defineEngine(...)`).
.NET-only: the config file cannot hold an engine, so code puts one in a target. The runner, `E2EFixture`,
`E2EHost.OpenAsync`, explore, mcp, and doctor run a handle target as it is. The target's platform is the
handle's, which every engine declares.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `name` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `engine` | [EngineHandle](/api/E2E.Engine/EngineHandle/) |  |

**Returns:** [E2EConfig](./)

<a id="E2E_E2EConfig_WithTarget__1_System_String_E2E_Engine_Engine___0__"></a>

### `WithTarget<TWorkerData>(string, Engine<TWorkerData>)`


```csharp
public E2EConfig WithTarget<TWorkerData>(string name, Engine<TWorkerData> engine)
```


A copy of the config whose target `name` runs the v2 engine `engine`, in place of the target of the same
name (which keeps its app, trace, and video) or after the others when none has it (upstream's `engine` of a target, the
`defineEngine(...)` result). .NET-only: the config file cannot hold an engine, so code puts one in a target.

**Type parameters**

| Name | Description |
| --- | --- |
| `TWorkerData` |  |

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `name` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `engine` | `Engine<TWorkerData>` |  |

**Returns:** [E2EConfig](./)

<a id="E2E_E2EConfig_WithToolFactories_"></a>
<a id="E2E_E2EConfig_WithToolFactories_System_Collections_Generic_IReadOnlyDictionary_System_String_E2E_AgentToolFactory__System_String_"></a>

### `WithToolFactories(IReadOnlyDictionary<string, AgentToolFactory>, string?)`


```csharp
public E2EConfig WithToolFactories(IReadOnlyDictionary<string, AgentToolFactory> factories, string? agent = null)
```


A copy of the config whose agent `agent` (the run's agent when null) also offers the tools `factories`
build from the config's services (upstream's `agents.default.tools` entries of the form `({ services }) => defineTool(...)`), a
factory replacing a declared tool of its name. .NET-only as a method: the config file cannot hold a function. Each factory is called with
the services once they start, before any app command starts; see [AgentToolFactory](/api/E2E/AgentToolFactory/).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `factories` | [IReadOnlyDictionary&lt;string, AgentToolFactory&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2) |  |
| `agent` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [E2EConfig](./)

<a id="E2E_E2EConfig_WithTools_"></a>
<a id="E2E_E2EConfig_WithTools_System_Collections_Generic_IReadOnlyDictionary_System_String_E2E_AgentTool__System_String_"></a>

### `WithTools(IReadOnlyDictionary<string, AgentTool>, string?)`


```csharp
public E2EConfig WithTools(IReadOnlyDictionary<string, AgentTool> tools, string? agent = null)
```


A copy of the config whose agent `agent` (the run's agent when null) has `tools` beside the project
tools its entry declares, a tool of the same name replacing the declared one (upstream's `agents.default.tools` holds
`defineTool(...)` calls, one of which can look at the screen through `getToolContext`). .NET-only: the config file holds
command tools, which cannot read the screen, so code adds the tools that can, as it sets `WithExecutor`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `tools` | [IReadOnlyDictionary&lt;string, AgentTool&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2) |  |
| `agent` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [E2EConfig](./)

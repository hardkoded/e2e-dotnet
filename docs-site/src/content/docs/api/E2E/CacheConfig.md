---
title: "CacheConfig"
description: "CacheConfig in E2E."
editUrl: false
prev: false
next: false
sidebar:
  label: "CacheConfig"
  hidden: true
---

<a id="E2E_CacheConfig"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class CacheConfig
```


**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Config/E2EConfig.cs)

## Properties

<a id="E2E_CacheConfig_Directory_"></a>
<a id="E2E_CacheConfig_Directory"></a>

### Directory


```csharp
public string Directory { get; init; }
```


Absolute cache directory. `cache.dir` resolves against the config directory; the default is `.e2e/cache`. `--cache-dir` (the environment variable `E2E_CACHE_DIR_OVERRIDE`), else a non-blank `E2E_CACHE_DIR`, replaces both.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_CacheConfig_Mode_"></a>
<a id="E2E_CacheConfig_Mode"></a>

### Mode


```csharp
public CacheMode Mode { get; init; }
```


Unset, it is [ReadWrite](/api/E2E/CacheMode/#E2E_CacheMode_ReadWrite), or [ReadOnly](/api/E2E/CacheMode/#E2E_CacheMode_ReadOnly) in CI.

**Value:** [CacheMode](/api/E2E/CacheMode/)

<a id="E2E_CacheConfig_Store_"></a>
<a id="E2E_CacheConfig_Store"></a>

### Store


```csharp
public IStepCache? Store { get; init; }
```


The store that replaces the file store at [Directory](#E2E_CacheConfig_Directory) (upstream's `cache.store`), or null. Set it with
[WithCacheStore(IStepCache)](/api/E2E/E2EConfig/#E2E_E2EConfig_WithCacheStore_E2E_IStepCache_): the config file cannot name one.

**Value:** [IStepCache](/api/E2E/IStepCache/)

<a id="E2E_CacheConfig_Strict_"></a>
<a id="E2E_CacheConfig_Strict"></a>

### Strict


```csharp
public bool Strict { get; init; }
```


When true, an `act` the cache does not replay whole fails (`REPLAY_STALE`, `REPLAY_MISSING`) instead of running live. Needs the
replay cache: strict with the cache off is `INVALID_CONFIG`.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

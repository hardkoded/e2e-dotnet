---
title: "ContextOptions"
description: "What CreateAsync takes. Upstream's ContextOptions (types.ts)."
editUrl: false
prev: false
next: false
sidebar:
  label: "ContextOptions"
  hidden: true
---

<a id="E2E_ContextOptions"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed record ContextOptions : IEquatable<ContextOptions>
```


What [CreateAsync(ContextOptions)](/api/E2E/Context/#E2E_Context_CreateAsync_E2E_ContextOptions_) takes. Upstream's `ContextOptions` (`types.ts`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;ContextOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/Context.cs)

## Properties

<a id="E2E_ContextOptions_Name_"></a>
<a id="E2E_ContextOptions_Name"></a>

### Name


```csharp
public string? Name { get; init; }
```


The context's name, 1 through 64 ASCII letters, numbers, `_`, `-`, or `.`: its steps are told under it in the report, and its video,
screenshots, and recordings are named after it. Case does not tell two names apart. `default`, `video`, and `launch-<n>` are the
test's own.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_ContextOptions_Session_"></a>
<a id="E2E_ContextOptions_Session"></a>

### Session


```csharp
public string? Session { get; init; }
```


The name of a saved session the context starts from: one a setup test saves, and the test lists in its sessions.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

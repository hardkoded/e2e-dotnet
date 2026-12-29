---
title: "TestLaunchOptions"
description: "What a test's LaunchAsync (the launch fixture) takes. A named client can restore a saved session or a storage snapshot, never both. Upstream's TestLaunchOpti..."
editUrl: false
prev: false
next: false
sidebar:
  label: "TestLaunchOptions"
  hidden: true
---

<a id="E2E_TestLaunchOptions"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed record TestLaunchOptions : IEquatable<TestLaunchOptions>
```


What a test's `LaunchAsync` (the `launch` fixture) takes. A named client can restore a saved session or a storage snapshot, never
both. Upstream's `TestLaunchOptions` (`types/context.ts`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;TestLaunchOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/Context.cs)

## Properties

<a id="E2E_TestLaunchOptions_Name_"></a>
<a id="E2E_TestLaunchOptions_Name"></a>

### Name


```csharp
public required string Name { get; init; }
```


What the context is called in the test's report, and what scopes its replay recordings: 1 through 64 ASCII letters, digits, `_`,
`-`, or `.`, with at least one character other than `.`; never `default` or `video`, in any letter case. A test
uses a name once, told apart by more than case: it stays taken after the context closed. Only a context that failed before its session
opened frees its name.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_TestLaunchOptions_Overrides_"></a>
<a id="E2E_TestLaunchOptions_Overrides"></a>

### Overrides


```csharp
public object? Overrides { get; init; }
```


Engine-specific settings for this client alone: see [Overrides](/api/E2E/ContextOptions/#E2E_ContextOptions_Overrides).

**Value:** [object](https://learn.microsoft.com/dotnet/api/system.object)

<a id="E2E_TestLaunchOptions_Session_"></a>
<a id="E2E_TestLaunchOptions_Session"></a>

### Session


```csharp
public string? Session { get; init; }
```


The name of a saved session the context starts from: one a setup test saves, and the test lists in its sessions.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_TestLaunchOptions_Signal_"></a>
<a id="E2E_TestLaunchOptions_Signal"></a>

### Signal


```csharp
public CancellationToken? Signal { get; init; }
```


Cancels opening the context and every operation on it. Upstream's `signal`.

**Value:** [CancellationToken?](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken)

<a id="E2E_TestLaunchOptions_Storage_"></a>
<a id="E2E_TestLaunchOptions_Storage"></a>

### Storage


```csharp
public Blob? Storage { get; init; }
```


Storage the context starts from, restored into it when it opens: the bytes a capture returned, as a [Blob](/api/E2E.Engine/Blob/).
The bytes hold credentials in plaintext: keep them out of logs and version control. Never with [Session](#E2E_TestLaunchOptions_Session).

**Value:** [Blob](/api/E2E.Engine/Blob/)

<a id="E2E_TestLaunchOptions_Target_"></a>
<a id="E2E_TestLaunchOptions_Target"></a>

### Target


```csharp
public string? Target { get; init; }
```


The configured target the context opens on: left out, the test's own target.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

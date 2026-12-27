---
title: "ReplayCheck"
description: "One condition a cached step must meet on the final screen before its replay passes. It finds its element by exactly one of TestId, Role or Text. Upstream's R..."
editUrl: false
prev: false
next: false
sidebar:
  label: "ReplayCheck"
  hidden: true
---

<a id="E2E_ReplayCheck"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed record ReplayCheck : IEquatable<ReplayCheck>
```


One condition a cached step must meet on the final screen before its replay passes. It finds its element by exactly one of
[TestId](#E2E_ReplayCheck_TestId), [Role](#E2E_ReplayCheck_Role) or [Text](#E2E_ReplayCheck_Text). Upstream's `ReplayCheck` (`cache/checks.ts`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;ReplayCheck&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Cache/Checks.cs)

## Properties

<a id="E2E_ReplayCheck_BeforeLabel_"></a>
<a id="E2E_ReplayCheck_BeforeLabel"></a>

### BeforeLabel


```csharp
public string? BeforeLabel { get; init; }
```


Label that container showed before the action, when the action changed it.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_ReplayCheck_Check_"></a>
<a id="E2E_ReplayCheck_Check"></a>

### Check


```csharp
public string Check { get; init; }
```


Condition to test. `pattern` accepts one `{positive}` or `{integer}` slot in [Expected](#E2E_ReplayCheck_Expected).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_ReplayCheck_Expected_"></a>
<a id="E2E_ReplayCheck_Expected"></a>

### Expected


```csharp
public string? Expected { get; init; }
```


Expected text, value, pattern or count. Required by `exact`, `contains`, `pattern`, `value` and `count`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_ReplayCheck_Name_"></a>
<a id="E2E_ReplayCheck_Name"></a>

### Name


```csharp
public string? Name { get; init; }
```


Accessible name. Only valid with [Role](#E2E_ReplayCheck_Role).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_ReplayCheck_Role_"></a>
<a id="E2E_ReplayCheck_Role"></a>

### Role


```csharp
public string? Role { get; init; }
```


Role of the element, narrowed by [Name](#E2E_ReplayCheck_Name) when present.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_ReplayCheck_TestId_"></a>
<a id="E2E_ReplayCheck_TestId"></a>

### TestId


```csharp
public string? TestId { get; init; }
```


Test ID of the element.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_ReplayCheck_Text_"></a>
<a id="E2E_ReplayCheck_Text"></a>

### Text


```csharp
public string? Text { get; init; }
```


Exact visible text of the element.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_ReplayCheck_WithinLabel_"></a>
<a id="E2E_ReplayCheck_WithinLabel"></a>

### WithinLabel


```csharp
public string? WithinLabel { get; init; }
```


Label the [WithinTestId](#E2E_ReplayCheck_WithinTestId) container must show, so a reused row does not match.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_ReplayCheck_WithinTestId_"></a>
<a id="E2E_ReplayCheck_WithinTestId"></a>

### WithinTestId


```csharp
public string? WithinTestId { get; init; }
```


Test ID of the one container to search in.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

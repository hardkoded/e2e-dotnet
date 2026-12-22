---
title: "SoftScreenExpect"
description: "The screen matchers of ScreenExpect, but an ASSERTION_FAILED or LOCATOR_AMBIGUOUS is kept on the session instead of thrown, as SoftLocatorExpect does."
editUrl: false
prev: false
next: false
sidebar:
  label: "SoftScreenExpect"
  hidden: true
---

<a id="E2E_SoftScreenExpect"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class SoftScreenExpect
```


The screen matchers of [ScreenExpect](/api/E2E/ScreenExpect/), but an
`ASSERTION_FAILED` or `LOCATOR_AMBIGUOUS` is kept on the session instead of thrown, as [SoftLocatorExpect](/api/E2E/SoftLocatorExpect/) does.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Expect/Soft.cs)

## Properties

<a id="E2E_SoftScreenExpect_Not_"></a>
<a id="E2E_SoftScreenExpect_Not"></a>

### Not


```csharp
public SoftScreenExpect Not { get; }
```


Inverts the matcher, as [Not](/api/E2E/ScreenExpect/#E2E_ScreenExpect_Not). A failure is still kept, not thrown.

**Value:** [SoftScreenExpect](./)

## Methods

<a id="E2E_SoftScreenExpect_ToHaveScreenshotAsync_"></a>
<a id="E2E_SoftScreenExpect_ToHaveScreenshotAsync_E2E_ScreenScreenshotOptions_System_String_"></a>

### ToHaveScreenshotAsync(ScreenScreenshotOptions, string?)


```csharp
public Task ToHaveScreenshotAsync(ScreenScreenshotOptions options, string? callerFile = null)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [ScreenScreenshotOptions](/api/E2E/ScreenScreenshotOptions/) |  |
| `callerFile` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_SoftScreenExpect_ToHaveScreenshotAsync_System_String_E2E_ScreenScreenshotOptions_System_String_"></a>

### ToHaveScreenshotAsync(string?, ScreenScreenshotOptions?, string?)


```csharp
public Task ToHaveScreenshotAsync(string? name = null, ScreenScreenshotOptions? options = null, string? callerFile = null)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `name` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `options` | [ScreenScreenshotOptions](/api/E2E/ScreenScreenshotOptions/) |  |
| `callerFile` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

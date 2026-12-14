---
title: "CallFailureTranslation"
description: "Maps what a call failed with onto the engine taxonomy; committed says input may already have reached the app. Upstream's CallFailureTranslation."
editUrl: false
prev: false
next: false
sidebar:
  label: "CallFailureTranslation"
  hidden: true
---

<a id="E2E_Engine_CallFailureTranslation"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public delegate Exception CallFailureTranslation(Exception cause, string label, bool committed)
```


Maps what a call failed with onto the engine taxonomy; `committed` says input may already have reached the app. Upstream's `CallFailureTranslation`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cause` | [Exception](https://learn.microsoft.com/dotnet/api/system.exception) |  |
| `label` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `committed` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |

**Returns:** [Exception](https://learn.microsoft.com/dotnet/api/system.exception)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/Timing.cs)

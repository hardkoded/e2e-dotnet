---
title: "EvaluateException"
description: "What a function run in the app threw: its own failure, not the engine's. Upstream's EvaluateError."
editUrl: false
prev: false
next: false
sidebar:
  label: "EvaluateException"
  hidden: true
---

<a id="E2E_Electron_EvaluateException"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public sealed class EvaluateException : Exception, ISerializable
```


What a function run in the app threw: its own failure, not the engine's. Upstream's `EvaluateError`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [Exception](https://learn.microsoft.com/dotnet/api/system.exception)

**Implements:** [ISerializable](https://learn.microsoft.com/dotnet/api/system.runtime.serialization.iserializable)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/Evaluate.cs)

## Constructors

<a id="E2E_Electron_EvaluateException__ctor_"></a>
<a id="E2E_Electron_EvaluateException__ctor_System_String_"></a>

### EvaluateException(string)


```csharp
public EvaluateException(string message)
```


What a function run in the app threw: its own failure, not the engine's. Upstream's `EvaluateError`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `message` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

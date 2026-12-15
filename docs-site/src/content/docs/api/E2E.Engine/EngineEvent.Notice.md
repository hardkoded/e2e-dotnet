---
title: "EngineEvent.Notice"
description: "One line of progress, the one event doctor, prepare and start report. Upstream's EngineNoticeEvent."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineEvent.Notice"
  hidden: true
---

<a id="E2E_Engine_EngineEvent_Notice"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record EngineEvent.Notice : EngineEvent, IEquatable<EngineEvent>, IEquatable<EngineEvent.Notice>
```


One line of progress, the one event `doctor`, `prepare` and `start` report. Upstream's `EngineNoticeEvent`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [EngineEvent](/api/E2E.Engine/EngineEvent/)

**Implements:** [IEquatable&lt;EngineEvent&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;EngineEvent.Notice&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/EngineEvent.cs)

## Constructors

<a id="E2E_Engine_EngineEvent_Notice__ctor_"></a>
<a id="E2E_Engine_EngineEvent_Notice__ctor_System_String_"></a>

### Notice(string)


```csharp
public Notice(string Message)
```


One line of progress, the one event `doctor`, `prepare` and `start` report. Upstream's `EngineNoticeEvent`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Message` | [string](https://learn.microsoft.com/dotnet/api/system.string) | One line. Keep secrets out of it. |

## Properties

<a id="E2E_Engine_EngineEvent_Notice_Message_"></a>
<a id="E2E_Engine_EngineEvent_Notice_Message"></a>

### Message


```csharp
public string Message { get; init; }
```


One line. Keep secrets out of it.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

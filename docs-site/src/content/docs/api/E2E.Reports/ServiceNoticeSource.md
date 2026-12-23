---
title: "ServiceNoticeSource"
description: "A service, by its name (upstream's { kind: 'service', name })."
editUrl: false
prev: false
next: false
sidebar:
  label: "ServiceNoticeSource"
  hidden: true
---

<a id="E2E_Reports_ServiceNoticeSource"></a>

Namespace: [E2E.Reports](/api/E2E.Reports/)


```csharp
public sealed record ServiceNoticeSource : NoticeSource, IEquatable<NoticeSource>, IEquatable<ServiceNoticeSource>
```


A service, by its name (upstream's `{ kind: 'service', name }`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [NoticeSource](/api/E2E.Reports/NoticeSource/)

**Implements:** [IEquatable&lt;NoticeSource&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;ServiceNoticeSource&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/Events.cs)

## Constructors

<a id="E2E_Reports_ServiceNoticeSource__ctor_"></a>
<a id="E2E_Reports_ServiceNoticeSource__ctor_System_String_"></a>

### ServiceNoticeSource(string)


```csharp
public ServiceNoticeSource(string Name)
```


A service, by its name (upstream's `{ kind: 'service', name }`).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Name` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

## Properties

<a id="E2E_Reports_ServiceNoticeSource_Name_"></a>
<a id="E2E_Reports_ServiceNoticeSource_Name"></a>

### Name


```csharp
public string Name { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

---
title: "FilterNoticeSource"
description: "A test filter (upstream's { kind: 'filter', name? }). Name is null when the line is about the filters as a whole, such as the count of changed files."
editUrl: false
prev: false
next: false
sidebar:
  label: "FilterNoticeSource"
  hidden: true
---

<a id="E2E_Reports_FilterNoticeSource"></a>

Namespace: [E2E.Reports](/api/E2E.Reports/)


```csharp
public sealed record FilterNoticeSource : NoticeSource, IEquatable<NoticeSource>, IEquatable<FilterNoticeSource>
```


A test filter (upstream's `{ kind: 'filter', name? }`). `Name` is null when the line is about the filters as a whole, such
as the count of changed files.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [NoticeSource](/api/E2E.Reports/NoticeSource/)

**Implements:** [IEquatable&lt;NoticeSource&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;FilterNoticeSource&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/Events.cs)

## Constructors

<a id="E2E_Reports_FilterNoticeSource__ctor_"></a>
<a id="E2E_Reports_FilterNoticeSource__ctor_System_String_"></a>

### FilterNoticeSource(string?)


```csharp
public FilterNoticeSource(string? Name = null)
```


A test filter (upstream's `{ kind: 'filter', name? }`). `Name` is null when the line is about the filters as a whole, such
as the count of changed files.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Name` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

## Properties

<a id="E2E_Reports_FilterNoticeSource_Name_"></a>
<a id="E2E_Reports_FilterNoticeSource_Name"></a>

### Name


```csharp
public string? Name { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

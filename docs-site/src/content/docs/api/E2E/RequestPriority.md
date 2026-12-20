---
title: "RequestPriority"
description: "Fetch's request priority hint (upstream's priority option). .NET's HTTP client has no wire setting for it, so the value is checked and kept without effect."
editUrl: false
prev: false
next: false
sidebar:
  label: "RequestPriority"
  hidden: true
---

<a id="E2E_RequestPriority"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public enum RequestPriority
```


Fetch's request priority hint (upstream's `priority` option). .NET's HTTP client has no wire setting for it, so the value is checked and kept without effect.

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/Request.cs)

## Fields

<a id="E2E_RequestPriority_Auto"></a>

### Auto


```csharp
Auto = 0
```


No priority hint. The default.

**Value:** [RequestPriority](./)

<a id="E2E_RequestPriority_High"></a>

### High


```csharp
High = 1
```


A high-priority hint.

**Value:** [RequestPriority](./)

<a id="E2E_RequestPriority_Low"></a>

### Low


```csharp
Low = 2
```


A low-priority hint.

**Value:** [RequestPriority](./)

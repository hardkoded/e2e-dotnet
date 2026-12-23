---
title: "TypeParamResult"
description: "How TypeParamAsync entered the value. Upstream's 'filled' | 'keyboard'."
editUrl: false
prev: false
next: false
sidebar:
  label: "TypeParamResult"
  hidden: true
---

<a id="E2E_TypeParamResult"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public enum TypeParamResult
```


How `TypeParamAsync` entered the value. Upstream's `'filled' | 'keyboard'`.

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Agent/Executor.cs)

## Fields

<a id="E2E_TypeParamResult_Filled"></a>

### Filled


```csharp
Filled = 0
```


The node took the value as a fill.

**Value:** [TypeParamResult](./)

<a id="E2E_TypeParamResult_Keyboard"></a>

### Keyboard


```csharp
Keyboard = 1
```


The node was no input, so it was tapped and the value typed through the keyboard.

**Value:** [TypeParamResult](./)

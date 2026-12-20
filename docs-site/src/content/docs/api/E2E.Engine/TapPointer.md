---
title: "TapPointer"
description: "What sends a tap the test named as a mouse action rather than a touch: Mouse is upstream's pointer: 'mouse'. An engine that emulates a touchscreen sends a mo..."
editUrl: false
prev: false
next: false
sidebar:
  label: "TapPointer"
  hidden: true
---

<a id="E2E_Engine_TapPointer"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public enum TapPointer
```


What sends a tap the test named as a mouse action rather than a touch: [Mouse](#E2E_Engine_TapPointer_Mouse) is upstream's `pointer: 'mouse'`. An engine that
emulates a touchscreen sends a mouse click for it; any other engine reads it as a tap.

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/LocatorAction.cs)

## Fields

<a id="E2E_Engine_TapPointer_Mouse"></a>

### Mouse


```csharp
Mouse = 0
```


The test called `click()`, `dblclick()`, or `click({ count })`.

**Value:** [TapPointer](./)

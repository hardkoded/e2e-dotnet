---
title: "WebTypeOptions"
description: "What screen.Keyboard.TypeAsync takes beside the text on a web screen. Upstream's WebTypeOptions (web/fixtures.ts)."
editUrl: false
prev: false
next: false
sidebar:
  label: "WebTypeOptions"
  hidden: true
---

<a id="E2E_Engine_WebTypeOptions"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed class WebTypeOptions : ActionOptions
```


What `screen.Keyboard.TypeAsync` takes beside the text on a web screen. Upstream's `WebTypeOptions` (`web/fixtures.ts`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [ActionOptions](/api/E2E/ActionOptions/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/WebFixtures.cs)

## Properties

<a id="E2E_Engine_WebTypeOptions_Delay_"></a>
<a id="E2E_Engine_WebTypeOptions_Delay"></a>

### Delay


```csharp
public TimeSpan? Delay { get; init; }
```


Milliseconds between keys. Default: 0.

**Value:** [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan)

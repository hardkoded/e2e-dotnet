---
title: "EngineValidateResult"
description: "What ValidateApp may return (upstream's EngineValidateResult): returning null is upstream's void."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineValidateResult"
  hidden: true
---

<a id="E2E_Engine_EngineValidateResult"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record EngineValidateResult : IEquatable<EngineValidateResult>
```


What [ValidateApp](/api/E2E.Engine/IEngine/#E2E_Engine_IEngine_ValidateApp_E2E_Engine_EngineAppDeclaration_E2E_Engine_EngineAppCheckInfo_) may return (upstream's `EngineValidateResult`): returning null is upstream's `void`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;EngineValidateResult&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/IEngine.cs)

## Properties

<a id="E2E_Engine_EngineValidateResult_AppIdentity_"></a>
<a id="E2E_Engine_EngineValidateResult_AppIdentity"></a>

### AppIdentity


```csharp
public string? AppIdentity { get; init; }
```


Stable, non-secret identity of the app (a bundle id, a resolved build path) that binds saved sessions when the app has no
`url`, and names the pinned app a session launches. The harness refuses an empty one at config load.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

---
title: "EngineValidateOptions"
description: "Handed to Validate beside the declaration. Upstream's EngineValidateOptions."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineValidateOptions"
  hidden: true
---

<a id="E2E_Engine_EngineValidateOptions"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record EngineValidateOptions : IEquatable<EngineValidateOptions>
```


Handed to [Validate](/api/E2E.Engine/IEngine/#E2E_Engine_IEngine_Validate_E2E_Engine_EngineAppDeclaration_E2E_Engine_EngineValidateOptions_) beside the declaration. Upstream's `EngineValidateOptions`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;EngineValidateOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/IEngine.cs)

## Properties

<a id="E2E_Engine_EngineValidateOptions_FileApp_"></a>
<a id="E2E_Engine_EngineValidateOptions_FileApp"></a>

### FileApp


```csharp
public bool FileApp { get; init; }
```


The `url` names a file on the runner's disk, as the harness reads the URL. Refuse it if this surface cannot read local files.
The harness checks only [Location](/api/E2E.Engine/Observation/#E2E_Engine_Observation_Location), so `ObserveAsync` must report the location of the top-level document
it read, and leave out a child document unless both the document read and the browser's URL for it after the read are the app's. A URL
taken before the read decides nothing. Upstream's `EngineValidateOptions.fileApp`.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

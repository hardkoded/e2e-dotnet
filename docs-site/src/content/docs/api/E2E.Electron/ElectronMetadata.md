---
title: "ElectronMetadata"
description: "What Metadata names about the app an Electron context runs: the versions the app's last launch reported, else the installed binary's. Upstream's ElectronMeta..."
editUrl: false
prev: false
next: false
sidebar:
  label: "ElectronMetadata"
  hidden: true
---

<a id="E2E_Electron_ElectronMetadata"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public sealed class ElectronMetadata
```


What [Metadata](/api/E2E.Electron/ElectronContext/#E2E_Electron_ElectronContext_Metadata) names about the app an Electron context runs: the versions the app's last launch reported, else the
installed binary's. Upstream's `ElectronMetadata` (`electron/fixtures.ts`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/ElectronContext.cs)

## Properties

<a id="E2E_Electron_ElectronMetadata_Chromium_"></a>
<a id="E2E_Electron_ElectronMetadata_Chromium"></a>

### Chromium


```csharp
public string? Chromium { get; }
```


The Chromium version the app runs; &lt;a href="https://learn.microsoft.com/dotnet/csharp/language-reference/keywords/null"&gt;null&lt;/a&gt; before the app first launched.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_ElectronMetadata_Version_"></a>
<a id="E2E_Electron_ElectronMetadata_Version"></a>

### Version


```csharp
public string? Version { get; }
```


The Electron version, such as `39.2.0`; &lt;a href="https://learn.microsoft.com/dotnet/csharp/language-reference/keywords/null"&gt;null&lt;/a&gt; when it is not known yet.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

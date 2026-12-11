---
title: "BrowserDownload"
description: "A download the browser saved: the test's own file, kept until the test's context closes (upstream's waitForDownload result, { path, absolutePath, suggestedFilename }). The report keeps a redacted copy as a download artifact."
editUrl: false
prev: false
next: false
sidebar:
  label: "BrowserDownload"
  hidden: true
---

<a id="E2E_Engine_BrowserDownload"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record BrowserDownload : IEquatable<BrowserDownload>
```


A download the browser saved: the test's own file, kept until the test's context closes (upstream's `waitForDownload` result,
`{ path, absolutePath, suggestedFilename }`). The report keeps a redacted copy as a `download` artifact.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;BrowserDownload&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/IBrowserSession.cs)

## Properties

<a id="E2E_Engine_BrowserDownload_AbsolutePath_"></a>
<a id="E2E_Engine_BrowserDownload_AbsolutePath"></a>

### AbsolutePath


```csharp
public required string AbsolutePath { get; init; }
```


Where the file is on this machine.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_BrowserDownload_Path_"></a>
<a id="E2E_Engine_BrowserDownload_Path"></a>

### Path


```csharp
public required string Path { get; init; }
```


The saved file's absolute path, the same as [AbsolutePath](E2E.Engine/BrowserDownload.md#E2E_Engine_BrowserDownload_AbsolutePath_).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_BrowserDownload_SuggestedFilename_"></a>
<a id="E2E_Engine_BrowserDownload_SuggestedFilename"></a>

### SuggestedFilename


```csharp
public required string SuggestedFilename { get; init; }
```


The filename the page or the server suggested, as the browser saw it.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

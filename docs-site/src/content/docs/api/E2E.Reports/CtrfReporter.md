---
title: "CtrfReporter"
description: "The built-in ctrf reporter: the report in the Common Test Report Format in ctrf.json beside report.json, for any CTRF consumer. Writes nothing when the repor..."
editUrl: false
prev: false
next: false
sidebar:
  label: "CtrfReporter"
  hidden: true
---

<a id="E2E_Reports_CtrfReporter"></a>

Namespace: [E2E.Reports](/api/E2E.Reports/)


```csharp
public sealed class CtrfReporter : Reporter, IConfigurableReporter
```


The built-in `ctrf` reporter: the report in the Common Test Report Format in `ctrf.json` beside `report.json`, for any CTRF
consumer. Writes nothing when the report itself was not written. Upstream's `ctrf()` (`report/ctrf.ts`); list it in `reporters` as
`ctrf` (upstream's built-in id) or by its type name, with `{ "outputFile": "..." }` as its options.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [Reporter](/api/E2E.Reports/Reporter/)

**Implements:** [IConfigurableReporter](/api/E2E.Reports/IConfigurableReporter/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Report/CtrfReporter.cs)

## Constructors

<a id="E2E_Reports_CtrfReporter__ctor_"></a>
<a id="E2E_Reports_CtrfReporter__ctor"></a>

### CtrfReporter()


```csharp
public CtrfReporter()
```


The reporter with the default options.

<a id="E2E_Reports_CtrfReporter__ctor_E2E_Reports_CtrfReporterOptions_"></a>

### CtrfReporter(CtrfReporterOptions)


```csharp
public CtrfReporter(CtrfReporterOptions options)
```


The reporter with &lt;code class="paramref"&gt;options&lt;/code&gt;.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [CtrfReporterOptions](/api/E2E.Reports/CtrfReporterOptions/) |  |

## Properties

<a id="E2E_Reports_CtrfReporter_Name_"></a>
<a id="E2E_Reports_CtrfReporter_Name"></a>

### Name


```csharp
public override string Name { get; }
```


Label in diagnostics.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Methods

<a id="E2E_Reports_CtrfReporter_Configure_"></a>
<a id="E2E_Reports_CtrfReporter_Configure_System_Text_Json_JsonElement_"></a>

### Configure(JsonElement)


```csharp
public void Configure(JsonElement options)
```


Called once, right after the reporter is built, and only when the entry has `options`. The reporter rejects content it does not
know with a clear error that names the key, never the value: `e2e.config.json` is committed, so options hold no tokens.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [JsonElement](https://learn.microsoft.com/dotnet/api/system.text.json.jsonelement) |  |

<a id="E2E_Reports_CtrfReporter_ReportFilesAsync_"></a>
<a id="E2E_Reports_CtrfReporter_ReportFilesAsync_E2E_Reports_FinishedRun_System_Threading_CancellationToken_"></a>

### ReportFilesAsync(FinishedRun, CancellationToken)


```csharp
public override Task<IReadOnlyList<ReportFileRequest>> ReportFilesAsync(FinishedRun run, CancellationToken cancellationToken)
```


The files to write for the finished run, which the runner writes (upstream's `reportFiles`); awaited one minute, or a few seconds once the
run is forced to stop. It runs before every `OnRunFinishedAsync`, which then runs once the files are written.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `run` | [FinishedRun](/api/E2E.Reports/FinishedRun/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;IReadOnlyList&lt;ReportFileRequest&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

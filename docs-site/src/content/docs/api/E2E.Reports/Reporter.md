---
title: "Reporter"
description: "A reporter, listed in the reporters of e2e.config.json (upstream's Reporter, types.ts). OnRunFinishedAsync runs once, when the test run is over and report.js..."
editUrl: false
prev: false
next: false
sidebar:
  label: "Reporter"
  hidden: true
---

<a id="E2E_Reports_Reporter"></a>

Namespace: [E2E.Reports](/api/E2E.Reports/)


```csharp
public abstract class Reporter
```


A reporter, listed in the `reporters` of `e2e.config.json` (upstream's `Reporter`, `types.ts`). `OnRunFinishedAsync` runs
once, when the test run is over and `report.json` is final; the run is awaited for one minute, and the rows it returns print under the run's
output. `OnSummaryAsync` runs after it, with every reporter's rows. The token is cancelled when that budget runs out or the run is forced to stop, so a reporter hands it to its requests and leaves nothing
running behind. A reporter can never change the run's outcome: a failure or a timeout is one line on stderr. The test run ends when the
run fixture (`E2ERunFixture` of `E2E.NUnit` or `E2E.XUnit.V3`) is torn down, so a run without it calls no reporter. A reporter
has a public constructor with no parameters and no side effects; one that takes options also implements [IConfigurableReporter](/api/E2E.Reports/IConfigurableReporter/). The run fixture
builds the reporters when the run starts, so [OnEvent(RunEvent)](#E2E_Reports_Reporter_OnEvent_E2E_Reports_RunEvent_) sees the run's events as they happen, and calls the same instances when it ends.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Derived:** [CtrfReporter](/api/E2E.Reports/CtrfReporter/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Report/Reporter.cs)

## Properties

<a id="E2E_Reports_Reporter_Interactive_"></a>
<a id="E2E_Reports_Reporter_Interactive"></a>

### Interactive


```csharp
public virtual bool Interactive { get; }
```


Whether this reporter shows the run on the terminal (upstream's `interactive`), so the runner prints no run error itself. Only a reporter that
overrides [OnEvent(RunEvent)](#E2E_Reports_Reporter_OnEvent_E2E_Reports_RunEvent_) can show the run. False by default.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Reports_Reporter_Name_"></a>
<a id="E2E_Reports_Reporter_Name"></a>

### Name


```csharp
public abstract string Name { get; }
```


Label in diagnostics.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Methods

<a id="E2E_Reports_Reporter_OnEvent_"></a>
<a id="E2E_Reports_Reporter_OnEvent_E2E_Reports_RunEvent_"></a>

### OnEvent(RunEvent)


```csharp
public virtual void OnEvent(RunEvent runEvent)
```


Every run event as it happens, exactly what the list reporter renders (upstream's `onEvent`). Must not block or throw: a throw quarantines this
reporter's events for the rest of the run, with one line on stderr, and never changes the run's outcome. Event types are added over time; a
reporter handles the ones it knows and ignores the rest. Events arrive in [Seq](/api/E2E.Reports/RunEvent/#E2E_Reports_RunEvent_Seq) order, one at a time, from whichever thread
emitted them. A retried test emits [TestStartedEvent](/api/E2E.Reports/TestStartedEvent/) and [TestFinishedEvent](/api/E2E.Reports/TestFinishedEvent/) once per attempt, the later result holding every attempt so far.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `runEvent` | [RunEvent](/api/E2E.Reports/RunEvent/) |  |

<a id="E2E_Reports_Reporter_OnRunFinishedAsync_"></a>
<a id="E2E_Reports_Reporter_OnRunFinishedAsync_E2E_Reports_FinishedRun_System_Threading_CancellationToken_"></a>

### OnRunFinishedAsync(FinishedRun, CancellationToken)


```csharp
public virtual Task<IReadOnlyList<ReporterSummaryRow>?> OnRunFinishedAsync(FinishedRun run, CancellationToken cancellationToken)
```


Runs once the report is written; the returned rows print under the run's output and reach `OnSummaryAsync`. Null prints nothing.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `run` | [FinishedRun](/api/E2E.Reports/FinishedRun/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;IReadOnlyList&lt;ReporterSummaryRow&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Reports_Reporter_OnSummaryAsync_"></a>
<a id="E2E_Reports_Reporter_OnSummaryAsync_System_Collections_Generic_IReadOnlyList_E2E_Reports_ReporterSummaryRow__E2E_Reports_FinishedRun_System_Threading_CancellationToken_"></a>

### `OnSummaryAsync(IReadOnlyList<ReporterSummaryRow>, FinishedRun, CancellationToken)`


```csharp
public virtual Task OnSummaryAsync(IReadOnlyList<ReporterSummaryRow> rows, FinishedRun run, CancellationToken cancellationToken)
```


Runs last, even after a forced stop, with the finished run and every reporter's summary rows: each reporter's
`ReportFilesAsync` and then `OnRunFinishedAsync` rows, in `reporters` order (upstream's `onSummary`). It is
where a reporter prints: what it writes to the console here is redacted and goes to the stream it was written to, stdout included, so it can
print a document of its own. Reporters are called one after another, without waiting for the task of the one before; the run then waits for
the tasks for one minute, or a few seconds once it is forced to stop. The runner prints the rows itself unless an [Interactive](#E2E_Reports_Reporter_Interactive)
reporter overrides this method, which then shows them.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `rows` | [IReadOnlyList&lt;ReporterSummaryRow&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) |  |
| `run` | [FinishedRun](/api/E2E.Reports/FinishedRun/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Reports_Reporter_ReportFilesAsync_"></a>
<a id="E2E_Reports_Reporter_ReportFilesAsync_E2E_Reports_FinishedRun_System_Threading_CancellationToken_"></a>

### ReportFilesAsync(FinishedRun, CancellationToken)


```csharp
public virtual Task<IReadOnlyList<ReportFileRequest>> ReportFilesAsync(FinishedRun run, CancellationToken cancellationToken)
```


The files to write for the finished run, which the runner writes (upstream's `reportFiles`); awaited one minute, or a few seconds once the
run is forced to stop. It runs before every `OnRunFinishedAsync`, which then runs once the files are written.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `run` | [FinishedRun](/api/E2E.Reports/FinishedRun/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;IReadOnlyList&lt;ReportFileRequest&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

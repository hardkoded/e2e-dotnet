---
title: "CtrfReport"
description: "The report-1 document as .e2e/ctrf.json, in the Common Test Report Format (https://ctrf.io), so any CTRF consumer reads e2e results without knowing e2e. It r..."
editUrl: false
prev: false
next: false
sidebar:
  label: "CtrfReport"
  hidden: true
---

<a id="E2E_Reports_CtrfReport"></a>

Namespace: [E2E.Reports](/api/E2E.Reports/)


```csharp
public static class CtrfReport
```


The report-1 document as `.e2e/ctrf.json`, in the Common Test Report Format (https://ctrf.io), so any CTRF consumer reads e2e results without
knowing e2e. It reads the document only, as the JUnit report does: no test source, no app output, and no CI variable but `CI_PROJECT_DIR`,
which the JUnit report resolves artifact paths against too. Upstream's `report/ctrf.ts`. The port has no serial groups, so a result always
answers from its own attempts.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/obj/Release/net10.0/System.Text.RegularExpressions.Generator/System.Text.RegularExpressions.Generator.RegexGenerator/RegexGenerator.g.cs)

## Methods

<a id="E2E_Reports_CtrfReport_RenderCtrfReport_"></a>
<a id="E2E_Reports_CtrfReport_RenderCtrfReport_E2E_Reports_Report_E2E_Reports_CtrfReportOptions_"></a>

### RenderCtrfReport(Report, CtrfReportOptions?)


```csharp
public static string RenderCtrfReport(Report report, CtrfReportOptions? options = null)
```


Renders the report-1 document as a CTRF 0.3.0 document: one test per `<testcase>` of `junit.xml` outside its `run` suite,
each standing for one attempt with the ones before it in `retryAttempts`. A run-level error never becomes a test: the spec says global
errors must not be counted as test results, so each one is an entry of `results.errors`, and the run's exit code stays the signal that it
failed. Like every reporter it reads the document, never runner state, and it can never change run status. Upstream's `renderCtrfReport`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `report` | [Report](/api/E2E.Reports/Report/) |  |
| `options` | [CtrfReportOptions](/api/E2E.Reports/CtrfReportOptions/) |  |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)

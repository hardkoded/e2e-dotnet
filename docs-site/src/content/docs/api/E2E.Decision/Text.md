---
title: "Text"
description: "Upstream's text.ts."
editUrl: false
prev: false
next: false
sidebar:
  label: "Text"
  hidden: true
---

<a id="E2E_Decision_Text"></a>

Namespace: [E2E.Decision](/api/E2E.Decision/)


```csharp
public static class Text
```


Upstream's `text.ts`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Decision/Text.cs)

## Properties

<a id="E2E_Decision_Text_DrawnField_"></a>
<a id="E2E_Decision_Text_DrawnField"></a>

### DrawnField


```csharp
public static Ask<DrawnFieldAnswer> DrawnField { get; }
```


The drawn field to fill next and the exact string to enter, in one ask: the field as a short visual description the point questions
locate, the text as [TextAsk](#E2E_Decision_Text_TextAsk) takes it from the goal (upstream's `DRAWN_FIELD`).

**Value:** `Ask<DrawnFieldAnswer>`

<a id="E2E_Decision_Text_Paths_"></a>
<a id="E2E_Decision_Text_Paths"></a>

### Paths


```csharp
public static Ask<PathsAnswer> Paths { get; }
```


The project-relative paths to attach to a file input; empty when the goal supplies none (upstream's `PATHS`).

**Value:** `Ask<PathsAnswer>`

<a id="E2E_Decision_Text_Target_"></a>
<a id="E2E_Decision_Text_Target"></a>

### Target


```csharp
public static Ask<TargetAnswer> Target { get; }
```


The drawn control to tap next, as a short visual description the point questions then locate (upstream's `TARGET`). A decision
model picks among offered choices; which key of a drawn keypad comes next is the text model's call.

**Value:** `Ask<TargetAnswer>`

<a id="E2E_Decision_Text_TextAsk_"></a>
<a id="E2E_Decision_Text_TextAsk"></a>

### TextAsk


```csharp
public static Ask<TextAnswer> TextAsk { get; }
```


The exact string to enter in a field; empty or null when the goal supplies none (upstream's `TEXT`).

**Value:** `Ask<TextAnswer>`

<a id="E2E_Decision_Text_TextWithInputs_"></a>
<a id="E2E_Decision_Text_TextWithInputs"></a>

### TextWithInputs


```csharp
public static Ask<TextAnswer> TextWithInputs { get; }
```


[TextAsk](#E2E_Decision_Text_TextAsk) for a step with fresh inputs: a literal, or the pointer of the input to fill (upstream's `TEXT_WITH_INPUTS`).

**Value:** `Ask<TextAnswer>`

## Methods

<a id="E2E_Decision_Text_AskTextAsync_"></a>
<a id="E2E_Decision_Text_AskTextAsync__1_E2E_StepExecutorContext_E2E_IAgentModel_E2E_Decision_Ask___0__E2E_Decision_FieldInput_System_Threading_CancellationToken_"></a>

### `AskTextAsync<T>(StepExecutorContext, IAgentModel, Ask<T>, FieldInput, CancellationToken)`


```csharp
public static Task<T> AskTextAsync<T>(StepExecutorContext ctx, IAgentModel model, Ask<T> spec, FieldInput input, CancellationToken cancellationToken = default)
```


Upstream's `askText`. One structured call to the text model, recorded against the step budget and mapped onto the runner's error
codes. Never called for password fields; the harness still authorizes every path an upload names.

**Type parameters**

| Name | Description |
| --- | --- |
| `T` |  |

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `ctx` | [StepExecutorContext](/api/E2E/StepExecutorContext/) |  |
| `model` | [IAgentModel](/api/E2E/IAgentModel/) |  |
| `spec` | `Ask<T>` |  |
| `input` | [FieldInput](/api/E2E.Decision/FieldInput/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;T&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Decision_Text_WithoutSentenceStop_"></a>
<a id="E2E_Decision_Text_WithoutSentenceStop_E2E_ExecutorStep_System_String_"></a>

### WithoutSentenceStop(ExecutorStep, string)


```csharp
public static string WithoutSentenceStop(ExecutorStep step, string text)
```


Drops the full stop that ends an instruction from a field value (upstream's `withoutSentenceStop`). A value keeps it when a
param supplies it, when the instruction quotes it or names the stop, or when it is an abbreviation.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `step` | [ExecutorStep](/api/E2E/ExecutorStep/) |  |
| `text` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)

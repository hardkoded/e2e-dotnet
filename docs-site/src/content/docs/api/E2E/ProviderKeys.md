---
title: "ProviderKeys"
description: "What an executor does about the keys its agent signs in with. The run redacts the provider keys it finds in the environment on its own; these are for an exec..."
editUrl: false
prev: false
next: false
sidebar:
  label: "ProviderKeys"
  hidden: true
---

<a id="E2E_ProviderKeys"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public static class ProviderKeys
```


What an executor does about the keys its agent signs in with. The run redacts the provider keys it finds in the environment on its own;
these are for an executor that knows of others, or that cuts or keeps text before the run sees it. Upstream's `agent/provider-keys.ts`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Agent/ProviderKeys.cs)

## Methods

<a id="E2E_ProviderKeys_RedactProviderKeys_"></a>
<a id="E2E_ProviderKeys_RedactProviderKeys_System_String_"></a>

### RedactProviderKeys(string)


```csharp
public static string RedactProviderKeys(string text)
```


&lt;code class="paramref"&gt;text&lt;/code&gt; with every provider key the process knows replaced by its marker, and nothing else: no value a test or a session
learned, which a text built outside any one test may hold by chance. Upstream's `redactProviderKeys`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `text` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_ProviderKeys_RedactSecrets_"></a>
<a id="E2E_ProviderKeys_RedactSecrets_System_String_"></a>

### RedactSecrets(string)


```csharp
public static string RedactSecrets(string text)
```


&lt;code class="paramref"&gt;text&lt;/code&gt; with every secret and provider key the process knows replaced by its `<secret:name>` marker. The run
redacts whatever an executor returns; an executor calls this first on text it cuts short, since half a value is no longer a match, and
on text it keeps somewhere the run never reads. Upstream's `redactSecrets`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `text` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_ProviderKeys_RedactStepText_"></a>
<a id="E2E_ProviderKeys_RedactStepText_E2E_StepExecutorContext_System_String_"></a>

### RedactStepText(StepExecutorContext, string)


```csharp
public static string RedactStepText(StepExecutorContext context, string text)
```


&lt;code class="paramref"&gt;text&lt;/code&gt; redacted for the step &lt;code class="paramref"&gt;context&lt;/code&gt; runs: the run's secrets, the values this test learned, and every
provider key known now, but no value an earlier test learned, which text no test built (a prompt with an executor's own `System`)
may hold by chance. Call it last, right before the text leaves, so a key the agent's start made known is caught too. With a context
the run did not build, provider keys only. Upstream's `redactStepText`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `context` | [StepExecutorContext](/api/E2E/StepExecutorContext/) |  |
| `text` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_ProviderKeys_RegisterProviderKey_"></a>
<a id="E2E_ProviderKeys_RegisterProviderKey_System_String_System_String_"></a>

### RegisterProviderKey(string, string?)


```csharp
public static void RegisterProviderKey(string name, string? value)
```


Makes every ledger in the process redact &lt;code class="paramref"&gt;value&lt;/code&gt; as `<secret:name>` from now on: a key a model provider or an
agent signs in with, which is not a secret of the app. Trimmed, as a provider reads it. A value shorter than 20 or longer than 8192
characters is left alone, as is a null one (an unset variable). &lt;code class="paramref"&gt;name&lt;/code&gt; is what the marker shows: letters, digits,
`_`, `.`, and `-`. Upstream's `registerProviderKey`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `name` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `value` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

<a id="E2E_ProviderKeys_RegisterProviderKeys_"></a>
<a id="E2E_ProviderKeys_RegisterProviderKeys_System_Collections_Generic_IReadOnlyDictionary_System_String_System_String__"></a>

### `RegisterProviderKeys(IReadOnlyDictionary<string, string?>)`


```csharp
public static void RegisterProviderKeys(IReadOnlyDictionary<string, string?> env)
```


Registers the provider keys &lt;code class="paramref"&gt;env&lt;/code&gt; holds, under their variable names. Upstream's `registerProviderKeys`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `env` | [IReadOnlyDictionary&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2) |  |

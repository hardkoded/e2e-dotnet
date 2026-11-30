---
title: "EngineHandleAdapter"
description: ".NET-only (#2410): expresses an in-tree IEngine as an EngineHandle, so CreateEngineSession(EngineSessionOptions) has an input before #2341 defines the engine..."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineHandleAdapter"
  hidden: true
---

<a id="E2E_Engine_EngineHandleAdapter"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public static class EngineHandleAdapter
```


.NET-only (#2410): expresses an in-tree [IEngine](/api/E2E.Engine/IEngine/) as an [EngineHandle](/api/E2E.Engine/EngineHandle/), so
[CreateEngineSession(EngineSessionOptions)](/api/E2E.Engine/EngineSessions/#E2E_Engine_EngineSessions_CreateEngineSession_E2E_Engine_EngineSessionOptions_) has an input before #2341 defines the engines as handles. Upstream's engines
are handles; this adapter is removed with [IEngine](/api/E2E.Engine/IEngine/). The handle serves one attempt at a time, as one worker does. The pointer actions and the keyboard dismissal an [IEngineSession](/api/E2E.Engine/IEngineSession/) declares per session are declared on the [IEngine](/api/E2E.Engine/IEngine/) up front ([PointerActionKinds](/api/E2E.Engine/IEngine/#E2E_Engine_IEngine_PointerActionKinds), [CanDismissKeyboard](/api/E2E.Engine/IEngine/#E2E_Engine_IEngine_CanDismissKeyboard)), as a handle declares them. Each node an
observation or a locate returns is minted a [NodeRef](/api/E2E.Engine/NodeRef/) whose id is the engine's own [Ref](/api/E2E.Engine/SemanticNode/#E2E_Engine_SemanticNode_Ref), and the
adapter keeps the nodes by id so a `Perform` or `ReadStyle` on a ref reaches the engine with the node it minted. A locator an
engine does not resolve itself is resolved over its observation, so every handle has `Locate`, as upstream's engines do.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/EngineHandleAdapter.cs)

## Methods

<a id="E2E_Engine_EngineHandleAdapter_ToHandle_"></a>
<a id="E2E_Engine_EngineHandleAdapter_ToHandle_E2E_Engine_IEngine_E2E_Engine_EngineAppInfo_"></a>

### ToHandle(IEngine, EngineAppInfo?)


```csharp
public static EngineHandle ToHandle(IEngine engine, EngineAppInfo? app = null)
```


Builds the handle of &lt;code class="paramref"&gt;engine&lt;/code&gt;. &lt;code class="paramref"&gt;app&lt;/code&gt; is what `StartAsync` is given as the app under test.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `engine` | [IEngine](/api/E2E.Engine/IEngine/) |  |
| `app` | [EngineAppInfo](/api/E2E.Engine/EngineAppInfo/) |  |

**Returns:** [EngineHandle](/api/E2E.Engine/EngineHandle/)

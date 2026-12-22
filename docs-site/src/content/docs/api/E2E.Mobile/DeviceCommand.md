---
title: "DeviceCommand"
description: "One daemon request: the command, its positional arguments, its flags, and the structured input a few commands take beside them."
editUrl: false
prev: false
next: false
sidebar:
  label: "DeviceCommand"
  hidden: true
---

<a id="E2E_Mobile_DeviceCommand"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public sealed record DeviceCommand : IEquatable<DeviceCommand>
```


One daemon request: the command, its positional arguments, its flags, and the structured input a few commands take beside them.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;DeviceCommand&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/DeviceCommands.cs)

## Constructors

<a id="E2E_Mobile_DeviceCommand__ctor_"></a>
<a id="E2E_Mobile_DeviceCommand__ctor_System_String_System_Collections_Generic_IReadOnlyList_System_String__System_Text_Json_Nodes_JsonObject_System_Text_Json_Nodes_JsonObject_"></a>

### `DeviceCommand(string, IReadOnlyList<string>, JsonObject, JsonObject?)`


```csharp
public DeviceCommand(string Name, IReadOnlyList<string> Positionals, JsonObject Flags, JsonObject? Input = null)
```


One daemon request: the command, its positional arguments, its flags, and the structured input a few commands take beside them.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Name` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `Positionals` | [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) |  |
| `Flags` | [JsonObject](https://learn.microsoft.com/dotnet/api/system.text.json.nodes.jsonobject) |  |
| `Input` | [JsonObject](https://learn.microsoft.com/dotnet/api/system.text.json.nodes.jsonobject) |  |

## Properties

<a id="E2E_Mobile_DeviceCommand_Flags_"></a>
<a id="E2E_Mobile_DeviceCommand_Flags"></a>

### Flags


```csharp
public JsonObject Flags { get; init; }
```


**Value:** [JsonObject](https://learn.microsoft.com/dotnet/api/system.text.json.nodes.jsonobject)

<a id="E2E_Mobile_DeviceCommand_Input_"></a>
<a id="E2E_Mobile_DeviceCommand_Input"></a>

### Input


```csharp
public JsonObject? Input { get; init; }
```


**Value:** [JsonObject](https://learn.microsoft.com/dotnet/api/system.text.json.nodes.jsonobject)

<a id="E2E_Mobile_DeviceCommand_Name_"></a>
<a id="E2E_Mobile_DeviceCommand_Name"></a>

### Name


```csharp
public string Name { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_DeviceCommand_Positionals_"></a>
<a id="E2E_Mobile_DeviceCommand_Positionals"></a>

### Positionals


```csharp
public IReadOnlyList<string> Positionals { get; init; }
```


**Value:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Mobile_DeviceCommand_RpcMethod_"></a>
<a id="E2E_Mobile_DeviceCommand_RpcMethod"></a>

### RpcMethod


```csharp
public string RpcMethod { get; }
```


The JSON-RPC method that carries it. A lease command has a method of its own, `agent_device.lease.allocate`
and its two siblings, and takes its fields as params; every other command goes through `agent_device.command`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

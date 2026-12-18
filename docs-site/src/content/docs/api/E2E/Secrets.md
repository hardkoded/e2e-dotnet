---
title: "Secrets"
description: "The secrets declared in e2e.config.json. Each value comes from E2E_SECRET_{NAME} when it is set, else from the config. The name is uppercased and every chara..."
editUrl: false
prev: false
next: false
sidebar:
  label: "Secrets"
  hidden: true
---

<a id="E2E_Secrets"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class Secrets
```


The secrets declared in `e2e.config.json`. Each value comes from
`E2E_SECRET_{NAME}` when it is set, else from the config. The name is
uppercased and every character other than A-Z and 0-9 becomes an underscore.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Values/Secret.cs)

## Properties

<a id="E2E_Secrets_Current_"></a>
<a id="E2E_Secrets_Current"></a>

### Current


```csharp
public static Secrets Current { get; }
```


The secrets of the config the running session or service holds (upstream's global `secrets`, so `secrets.get(name)` in a
service reads `Secrets.Current.Get(name)`). .NET-only: upstream's `secrets.get` is a module function, and a .NET instance
method cannot share its name with a static one. Throws `SECRET_UNAVAILABLE` outside a run (upstream returns a deferred handle at config
evaluation, which the port does not have; `E2EConfig.Secrets` serves a config).

**Value:** [Secrets](./)

<a id="E2E_Secrets_Empty_"></a>
<a id="E2E_Secrets_Empty"></a>

### Empty


```csharp
public static Secrets Empty { get; }
```


**Value:** [Secrets](./)

<a id="E2E_Secrets_Names_"></a>
<a id="E2E_Secrets_Names"></a>

### Names


```csharp
public IEnumerable<string> Names { get; }
```


**Value:** [IEnumerable&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ienumerable-1)

## Methods

<a id="E2E_Secrets_EnvironmentVariable_"></a>
<a id="E2E_Secrets_EnvironmentVariable_System_String_"></a>

### EnvironmentVariable(string)


```csharp
public static string EnvironmentVariable(string name)
```


The override variable for a secret name, such as `E2E_SECRET_STRIPE_KEY` for `stripe-key`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `name` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Secrets_Get_"></a>
<a id="E2E_Secrets_Get_System_String_"></a>

### Get(string)


```csharp
public Secret Get(string name)
```


The configured secret (upstream's `secrets.get`, `secrets.ts`), a deferred handle for a name the config does not declare:
filling or passing it fails with `SECRET_UNAVAILABLE` (see [Require(string)](https://learn.microsoft.com/dotnet/api/system.string)),
naming the `E2E_SECRET_<NAME>` variable and, when the name is a credential or its password handle, that the password is
`Credentials.User(name).Password` (upstream's `credentialNamed` hint). The message holds names only, never a value.
The credentials come with the [Secrets](./) the config built.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `name` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [Secret](/api/E2E/Secret/)

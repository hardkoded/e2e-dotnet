---
title: "SerialAttribute"
description: "Makes the tests of an E2ETest class a serial group, as upstream's test.describe(..., { serial: true }): the members share one session, so the page state of o..."
editUrl: false
prev: false
next: false
sidebar:
  label: "SerialAttribute"
  hidden: true
---

<a id="E2E_TUnit_SerialAttribute"></a>

Namespace: [E2E.TUnit](/api/E2E.TUnit/)


```csharp
[AttributeUsage(AttributeTargets.Class, Inherited = true)]
public sealed class SerialAttribute : Attribute
```


Makes the tests of an [E2ETest](/api/E2E.TUnit/E2ETest/) class a serial group, as upstream's `test.describe(..., { serial: true })`: the members
share one session, so the page state of one member is still there in the next. .NET-only shape (the port has no serial groups, the runner owns them):
TUnit builds one class instance for each test, so the session is kept for the class, and TUnit runs the members, so give them `[NotInParallel]`
and `[DependsOn]` to fix their sequence. After a member fails, the later members are skipped. The session starts with the first member,
commits the replay cache at the end of the group (TUnit's `[After(Class)]` hook), and is the first member's, so its title applies to all.
A member with data rows, a `[Retry]` member, and a `[Fixme]` member are refused (`COLLECTION_ERROR`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [Attribute](https://learn.microsoft.com/dotnet/api/system.attribute)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.TUnit/SerialAttribute.cs)

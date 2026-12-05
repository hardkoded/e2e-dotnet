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

<a id="E2E_XUnit_V3_SerialAttribute"></a>

Namespace: [E2E.XUnit.V3](/api/E2E.XUnit.V3/)


```csharp
[AttributeUsage(AttributeTargets.Class, Inherited = true)]
public sealed class SerialAttribute : Attribute
```


Makes the tests of an [E2ETest](/api/E2E.XUnit.V3/E2ETest/) class a serial group, as upstream's `test.describe(..., { serial: true })`: the members
share one session, so the page state of one member is still there in the next. .NET-only shape (the port has no serial groups, the runner owns them):
xUnit builds one class instance for each test, so the session is kept for the class and the members run one after another in the class's method
order (give the class a `[TestMethodOrderer]` to fix it). After a member fails, the later members are skipped. The session starts with the first member,
commits the replay cache at the end of the group (after the last member), and is the first member's,
so its title and `[Agent]` apply to all. The members are the `[Fact]` methods of the class: a `[Theory]` or
`[Fixme]` member is refused (`COLLECTION_ERROR`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [Attribute](https://learn.microsoft.com/dotnet/api/system.attribute)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.XUnit.V3/SerialAttribute.cs)

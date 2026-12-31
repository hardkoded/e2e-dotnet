---
title: "E2ETest"
description: "Base class for a TUnit test that drives the app. A before-test hook starts one engine session. An after-test hook commits the replay cache from the TUnit res..."
editUrl: false
prev: false
next: false
sidebar:
  label: "E2ETest"
  hidden: true
---

<a id="E2E_TUnit_E2ETest"></a>

Namespace: [E2E.TUnit](/api/E2E.TUnit/)


```csharp
[TestExecutor<LooksBeforeTeardownExecutor>]
public abstract class E2ETest : E2EFixture, ITestEndEventReceiver, ITestRegisteredEventReceiver, IEventReceiver
```


Base class for a TUnit test that drives the app. A before-test hook starts one engine session.
An after-test hook commits the replay cache from the TUnit result: a pass or a skip records
verified acts, a failure evicts the unverified ones it recorded or replayed, and a cancelled test
leaves the cache alone. A derived `[After(Test)]` hook that throws fails the test, and the cache sees that failure: the commit
runs when TUnit ends the test, because the result holds the hook's failure only then. The first attempt can replay. `[Retry]` attempts call the model and still
record. TUnit builds one instance per test, so the session lives on the instance.
Each `Expect.Soft` failure is kept on the session. The test body runs on, and the test
fails when its after-test hook runs, with every soft failure in one message.
Settings come from [E2EFixture](/api/E2E/E2EFixture/).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [E2EFixture](/api/E2E/E2EFixture/)

**Implements:** `ITestEndEventReceiver`, `ITestRegisteredEventReceiver`, `IEventReceiver`

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.TUnit/E2ETest.cs)

## Properties

<a id="E2E_TUnit_E2ETest_Order_"></a>
<a id="E2E_TUnit_E2ETest_Order"></a>

### Order


```csharp
public int Order { get; }
```


Runs after every hook, when the test result holds what a derived `[After(Test)]` hook threw: the verdict is the test body's, the soft
failures', or the result's own, and then the session is completed and disposed.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_TUnit_E2ETest_SessionStartToken_"></a>
<a id="E2E_TUnit_E2ETest_SessionStartToken"></a>

### SessionStartToken


```csharp
protected CancellationToken SessionStartToken { get; }
```


.NET-only: the cancellation token of the before-test hook that starts the session (TUnit's hook timeout and the run's cancellation).
[CreateEngine()](/api/E2E/E2EFixture/#E2E_E2EFixture_CreateEngine) runs inside that hook and can wait on it, so a subclass that blocks there passes this token, not the test's.

**Value:** [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken)

<a id="E2E_TUnit_E2ETest_Stage_"></a>
<a id="E2E_TUnit_E2ETest_Stage"></a>

### Stage


```csharp
public EventReceiverStage Stage { get; }
```


Runs after every hook, when the test result holds what a derived `[After(Test)]` hook threw: the verdict is the test body's, the soft
failures', or the result's own, and then the session is completed and disposed.

**Value:** `EventReceiverStage`

## Methods

<a id="E2E_TUnit_E2ETest_CacheTitle_"></a>
<a id="E2E_TUnit_E2ETest_CacheTitle_TUnit_Core_TestContext_"></a>

### CacheTitle(TestContext)


```csharp
protected virtual string CacheTitle(TestContext test)
```


The test's title: its cache identity, and the `Test:` line every prompt's context opens with.
The default is the class and method name, with every argument in full, so each test and
each data row keeps its own replay. The TUnit display name is not used, because a display name
can be changed by an attribute or shortened for long arguments. A generic class is written
with its type arguments by simple name, as NUnit writes it, so a new assembly version does
not change the title.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `test` | `TestContext` |  |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_TUnit_E2ETest_FinishE2ESerialGroupAsync_"></a>
<a id="E2E_TUnit_E2ETest_FinishE2ESerialGroupAsync_TUnit_Core_ClassHookContext_System_Threading_CancellationToken_"></a>

### FinishE2ESerialGroupAsync(ClassHookContext, CancellationToken)


```csharp
[After(HookType.Class)]
public static Task FinishE2ESerialGroupAsync(ClassHookContext context, CancellationToken cancellationToken)
```


Ends the serial group: completes the session the members shared with the first failure of the group, if any, and disposes it. TUnit runs this
hook once for each class, after its last member.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `context` | `ClassHookContext` |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_TUnit_E2ETest_FinishE2ESessionAsync_"></a>
<a id="E2E_TUnit_E2ETest_FinishE2ESessionAsync_TUnit_Core_TestContext_System_Threading_CancellationToken_"></a>

### FinishE2ESessionAsync(TestContext, CancellationToken)


```csharp
[After(HookType.Test)]
public Task FinishE2ESessionAsync(TestContext context, CancellationToken cancellationToken)
```


The base class hook runs after the derived ones, so a teardown has run. It collects the soft failures and a handler failure
the teardown left, and hands the session to [OnTestEnd(TestContext)](#E2E_TUnit_E2ETest_OnTestEnd_TUnit_Core_TestContext_): TUnit sets the test result, which holds a failure of a
derived `[After(Test)]` hook, only after every hook has run.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `context` | `TestContext` |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_TUnit_E2ETest_Fixme_"></a>
<a id="E2E_TUnit_E2ETest_Fixme_System_Boolean_System_String_"></a>

### Fixme(bool, string?)


```csharp
public void Fixme(bool condition = true, string? reason = null)
```


Skips the running test as fixme when `condition` holds (upstream's `test.fixme(condition, reason)`). The skip reports
the cause `fixme` and the reason `fixme`, or `fixme: <reason>` for a reason that is not blank. Like `Skip.Test`
it ends the test method at once. A call from a setup test fails it with the message "Fixme() cannot skip a setup test" (the report code is `INVALID_ARGUMENT`); a call outside a test throws
[InvalidOperationException](https://learn.microsoft.com/dotnet/api/system.invalidoperationexception) where upstream has `COLLECTION_ERROR`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `condition` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |
| `reason` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

<a id="E2E_TUnit_E2ETest_OnTestEnd_"></a>
<a id="E2E_TUnit_E2ETest_OnTestEnd_TUnit_Core_TestContext_"></a>

### OnTestEnd(TestContext)


```csharp
public ValueTask OnTestEnd(TestContext context)
```


Runs after every hook, when the test result holds what a derived `[After(Test)]` hook threw: the verdict is the test body's, the soft
failures', or the result's own, and then the session is completed and disposed.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `context` | `TestContext` |  |

**Returns:** [ValueTask](https://learn.microsoft.com/dotnet/api/system.threading.tasks.valuetask)

<a id="E2E_TUnit_E2ETest_SetTimeout_"></a>
<a id="E2E_TUnit_E2ETest_SetTimeout_System_TimeSpan_"></a>

### SetTimeout(TimeSpan)


```csharp
public void SetTimeout(TimeSpan timeout)
```


Changes the running test's timeout from its body or a set-up, counted from the start of the attempt like the configured
`timeout`, which it replaces for this attempt (upstream's `test.setTimeout(timeout)`). A timeout shorter than the time already
spent times the test out at once. A timeout that is not a positive whole number of milliseconds, or above 2147483647, and a call from code
the test left running after its attempt ended are test errors, `INVALID_ARGUMENT`. A call outside a test throws
[InvalidOperationException](https://learn.microsoft.com/dotnet/api/system.invalidoperationexception) where upstream has `COLLECTION_ERROR`. A call from a teardown (a derived `[After(Test)]` hook, after the test method returned) is refused too.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `timeout` | [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan) |  |

<a id="E2E_TUnit_E2ETest_Slow_"></a>
<a id="E2E_TUnit_E2ETest_Slow_System_Boolean_System_String_"></a>

### Slow(bool, string?)


```csharp
public void Slow(bool condition = true, string? reason = null)
```


Triples the running test's timeout in force when `condition` holds, as Playwright's `test.slow()` does (upstream's
`test.slow(condition, reason)`): once per attempt, so a second call does nothing, and a retry is slowed again. After
[SetTimeout(TimeSpan)](#E2E_TUnit_E2ETest_SetTimeout_System_TimeSpan_) it triples that timeout. `reason` is not reported. It follows [SetTimeout(TimeSpan)](#E2E_TUnit_E2ETest_SetTimeout_System_TimeSpan_)'s rules: a call from a
teardown or code the test left running after it ended is a test error, `INVALID_ARGUMENT`, and a call outside a test throws
[InvalidOperationException](https://learn.microsoft.com/dotnet/api/system.invalidoperationexception) where upstream has `COLLECTION_ERROR`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `condition` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |
| `reason` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

<a id="E2E_TUnit_E2ETest_StartE2ESessionAsync_"></a>
<a id="E2E_TUnit_E2ETest_StartE2ESessionAsync_TUnit_Core_TestContext_System_Threading_CancellationToken_"></a>

### StartE2ESessionAsync(TestContext, CancellationToken)


```csharp
[Before(HookType.Test)]
public Task StartE2ESessionAsync(TestContext context, CancellationToken cancellationToken)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `context` | `TestContext` |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_TUnit_E2ETest_Step_"></a>
<a id="E2E_TUnit_E2ETest_Step_System_String_System_Func_System_Threading_Tasks_Task__"></a>

### `Step(string, Func<Task>)`


```csharp
public Task Step(string title, Func<Task> body)
```


Runs `body` as one step named `title` and returns what it returns (upstream's `test.step(title, body)`).
Reports show the title, with the calls `body` makes nested under it; steps nest. The step fails when `body`
throws, and the error goes on to the test. A blank title is a test error, `INVALID_ARGUMENT`; a call outside a test throws
[InvalidOperationException](https://learn.microsoft.com/dotnet/api/system.invalidoperationexception) where upstream has `COLLECTION_ERROR`, and one from code the test left running after it ended is cancelled.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `title` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `body` | [Func&lt;Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-1) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_TUnit_E2ETest_Step__1_System_String_System_Func_System_Threading_Tasks_Task___0___"></a>

### `Step<T>(string, Func<Task<T>>)`


```csharp
public Task<T> Step<T>(string title, Func<Task<T>> body)
```


Runs `body` as one step named `title` and returns what it returns (upstream's `test.step(title, body)`).
Reports show the title, with the calls `body` makes nested under it; steps nest. The step fails when `body`
throws, and the error goes on to the test. A blank title is a test error, `INVALID_ARGUMENT`; a call outside a test throws
[InvalidOperationException](https://learn.microsoft.com/dotnet/api/system.invalidoperationexception) where upstream has `COLLECTION_ERROR`, and one from code the test left running after it ended is cancelled.

**Type parameters**

| Name | Description |
| --- | --- |
| `T` |  |

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `title` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `body` | [Func&lt;Task&lt;T&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-1) |  |

**Returns:** [Task&lt;T&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

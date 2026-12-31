# Writing tests with TUnit

The `E2E.TUnit` package holds `E2E.TUnit.E2ETest`, a TUnit base class. Topic
`writing-tests` covers what every framework shares: locators, reads,
expectations, agent steps, and the `WebContext` member.

## Contents

- Project
- The base class
- Soft checks and polls
- Saved sessions
- The run fixture
- A complete example
- Run
- Mobile and Windows

## Project

```bash
dotnet new console -n MyApp.E2E
rm MyApp.E2E/Program.cs      # Windows: del MyApp.E2E\Program.cs
dotnet add MyApp.E2E package TUnit
dotnet add MyApp.E2E package E2E
dotnet add MyApp.E2E package E2E.TUnit
```

Delete the generated `Program.cs`: TUnit supplies the entry point, and a second
one fails the build. `e2e init --framework tunit` writes no
`Program.cs`.

TUnit runs on Microsoft.Testing.Platform, so the project is an executable
(`<OutputType>Exe</OutputType>`), and `dotnet run` or `dotnet test` starts it.
Put `e2e.config.json` in the project folder. Topic `setup` covers the config
and the browser install.

The session stops on the test's cancellation token, so calls on `App`,
`Screen`, `Agent`, `WebContext`, and `Expect.That` do not need a token.
`Expect.Poll` matchers do not see the session: pass the test's token to
`ToSatisfyAsync` or `ToBeAsync` so a cancelled run stops them. Write
`TUnit.Core.TestContext` in full, because `using E2E;` brings in
`E2E.TestContext` too.

## The base class

Derive each test class from `E2ETest`:

```csharp
using E2E;
using E2E.TUnit;

public sealed class BillingTests : E2ETest
{
}
```

- TUnit builds a new instance of the class for each test. A before-test hook
  of `E2ETest` starts one engine session, so every test gets a fresh browser
  context. An after-test hook commits the replay cache from the TUnit result:
  a pass or a skip records the completed acts whose replay checks passed, a
  failure evicts the unconfirmed ones, and a cancelled test leaves the cache
  alone.
- Your own `[Before(Test)]` hook runs after the session starts, and your own
  `[After(Test)]` hook runs before the session is committed. A check in an
  `[After(Test)]` hook after a failure confirms nothing. When the body passes
  and your `[After(Test)]` hook throws, TUnit fails the test, and the session
  is committed with that failure (the unconfirmed acts are evicted), as in the
  other adapters. The commit waits for TUnit's end-of-test event, because the
  hook's failure is in the test result only then.
- The first attempt can replay. The attempts of `[Retry]` call the model and still
  record. `[Repeat]` runs the test again, and each run's repeat number reaches
  `report.json` and the run events.
- The default cache title is the class and method name with every argument
  (`[Arguments]`, a data source) in full, so each row keeps its own replay.
  Override `CacheTitle(TestContext)` to change it.
- A generic class is written with its type arguments by simple name, as NUnit
  writes it, so a new assembly version does not change the title.
- `[Category("RealModel")]` marks a test that needs a real model.
- The fixture reads the same settings as the other frameworks: override a
  property such as `Config`, `BaseUrl`, or `CacheMode` on the class.
- When a test body fails, the app is looked at the moment it fails, before
  your `[After(Test)]` hook can navigate away, and the evidence goes in the
  failure.

## Soft checks and polls

- `Expect.Soft` failures do not stop the body. The test fails when its
  after-test hook runs, in one `ASSERTION_FAILED` that lists every soft
  failure. A soft failure before `Skip.Test(...)` fails the test, and the skip
  reason stays in the message.
- `Fixme(condition, reason)` on `E2ETest` (upstream's `test.fixme(condition, reason)`) skips the running test from its body, ending the method with `Skip.Test`: the report's skip has the cause `fixme` and the reason `fixme`, or `fixme: <reason>` for a reason that is not blank; a false condition skips nothing; a call from an `[E2ESetup]` test fails the setup test with "Fixme() cannot skip a setup test" (the report code is `INVALID_ARGUMENT`), and one outside a test throws `InvalidOperationException` where upstream collects a `COLLECTION_ERROR`.
- `[Fixme]` or `[Fixme("reason")]` on a test method registers it fixme (upstream's `test.fixme(title, fn)`). The test is reported skipped with the cause `fixme` and the reason `fixme`, or `fixme: <reason>` for a reason that is not blank, and its body never runs. It starts no session: the host reports it from collection, skipped and selected with `attempts: []` (a filter that also excludes it reports it unselected, with the cause `filtered`), as upstream's registered test is.
- `[FailOnAppError]` or `[FailOnAppError(false)]` on a test method or class sets upstream's `failOnAppError` test and describe option. It overrides the target's and the config's `failOnAppError`, the closest attribute wins (method, class, enclosing or base class), and each member of a `[Serial]` class keeps its own. A test that turns it on for a target whose engine reports no errors fails with `UNSUPPORTED_CAPABILITY` as its session opens.
- `[Serial]` on a TUnit `E2ETest` class makes its members one serial group (upstream's `test.describe(..., { serial: true })`, .NET-only shape). They share one session, so the page one member left is still there for the next. TUnit builds one class instance for each test, so the session is kept for the class and ends in TUnit's `[After(Class)]` hook, which commits the replay cache. Give the members `[NotInParallel]` and `[DependsOn]` to fix their sequence. After a member fails, the later members are skipped (`serial-predecessor-failed`), and the report holds one serial group with a record for each member. A member with data rows, `[Retry]`, or `[Fixme]` is refused (`COLLECTION_ERROR`).
- `[Only]` on a test method or a fixture class focuses it (upstream's `test.only` and `describe.only`). When any selected test is focused, the run executes the focused tests, those of a focused fixture and of the fixtures nested in it included, and reports every other test as skipped with the cause `filtered`. A CI run (`CI` set) refuses a focused test with `ONLY_IN_CI`, exit 2. A test that is both `[Fixme]` and `[Only]` stays focused (a skipped test stays focused, as upstream): it reports its skip, and a CI run refuses its `[Only]` too.
- `SetTimeout(TimeSpan)` on `E2ETest` (upstream's `test.setTimeout`) changes the running test's timeout from its body or a set-up, counted from the start of the attempt like the configured `timeout`, which it replaces for this attempt; a value shorter than the time already spent times the test out at once. It cuts the calls the test awaits, not a plain `Task.Delay`. A value that is not a positive whole number of milliseconds, or above 2147483647, and code the test left running after it ended fail with `INVALID_ARGUMENT`; a call outside a test throws `InvalidOperationException`. A call from a teardown (after the test method returned) is refused too.
- `Slow(bool condition = true, string? reason = null)` on `E2ETest` (upstream's `test.slow(condition, reason)`) triples the running test's timeout in force when the condition holds, from the body or set-up. It counts from the start of the attempt and follows `SetTimeout`'s rules: after `SetTimeout(TimeSpan.FromSeconds(10))` it gives 30 seconds, up to 2147483647 milliseconds. As in Playwright, it slows an attempt once: a second call does nothing, a retry is slowed again, and a later `SetTimeout` still replaces the timeout. A false condition does nothing; the reason is not reported. A call from a teardown after the session completed, a session that `host.OpenSessionAsync` opened, or code the test left running after it ended fails with `INVALID_ARGUMENT`; a call outside a test throws `InvalidOperationException`. Not ported: the `beforeAll` form, and `test.slow(title, fn)` (upstream has none either).
- `Step(title, body)` on `E2ETest` (upstream's `test.step`) runs `body` as one step named `title` and returns what it returns: `await Step("Log in as test user", async () => { ... })`. Reports show the title, with the calls `body` makes nested under it, and steps nest. The step fails when `body` throws, and the error goes on to the test; catch it to continue. Call it in a test body, a `[Before(HookType.Test)]` hook, or a `[After(HookType.Test)]` hook. The calls inside it are steps of the test like any other, and a failed soft assertion inside does not fail the step. In `report.json` it is a step of kind `step` with the api `test.step` and its title as the label, each step inside it carries its index as `parent` (the CTRF report writes it as `parent` in the step's `extra`), and step progress carries `identity.parentStepId`; the list reporter shows a running `Step` with the steps inside it, and keeps it in its output only when it failed or an agent step ran inside it. A blank title or no body fails with `INVALID_ARGUMENT`; a call outside a test throws `InvalidOperationException` where upstream collects a `COLLECTION_ERROR`, and one from code the test left running after it ended is cancelled. A `Fixme` inside it skips the test and the step passes; the port does not tell a host's own `Assert.Ignore` (or `Assert.Skip`) from a failure in a step. Not ported: `beforeAll` and `afterAll` hooks (the port has no suite hooks that `E2E` times), and the HTML report.
- `Expect.Poll` takes a predicate through `ToSatisfyAsync`, and every value matcher
  with an `Async` suffix (`ToBeAsync`, `ToEqualAsync`, `ToHaveLengthAsync`, ...). There is no
  `ToMatchAsync` with a constraint.

## Saved sessions

Sign in once, then start other tests signed in (upstream's `test.setup` and
`session`). Mark the sign-in test `[Test, E2ESetup("title", Saves = ["admin"])]`:
TUnit does not let a library define a test attribute, so `[E2ESetup]` goes
beside `[Test]`, and its title becomes the display name. The body signs in,
checks that it worked, and calls `await SaveSessionAsync("admin")` once for each
name in `Saves`. Mark a test or a class `[E2ESession("admin")]` to restore it
before the body runs.

```csharp
public sealed class Dashboard : E2ETest
{
    [Test, E2ESetup("authenticate as admin", Saves = ["admin"])]
    public async Task Authenticate()
    {
        var admin = Credentials.User("admin");
        await Screen.NavigateAsync("/login");
        await Screen.GetByLabel("Username").FillAsync(admin.Username);
        await Screen.GetByLabel("Password").FillAsync(admin.Password);
        await Screen.GetByRole("button", "Sign in").TapAsync();
        await Expect.That(Screen).ToHaveURLAsync("/dashboard");
        await SaveSessionAsync("admin");
    }

    [Test]
    [E2ESession("admin")]
    public async Task Opens_the_dashboard_directly()
    {
        await Screen.NavigateAsync("/dashboard");
    }
}
```

- A name saved twice, a name not in `Saves`, or a name in `Saves` the body
  never saved fails the setup test with `SESSION_CONTRACT`. `SaveSessionAsync`
  outside a setup test fails the same way. Nothing is saved when the setup
  test fails.
- A setup test gets the highest execution priority (`Priority.Critical`), so
  TUnit schedules it before the other tests. A test that restores a session
  nobody saved yet runs the setup test that declares it first, once per run, so
  a dependent can run alone (upstream's runner schedules the setup before its
  dependents too). The test that needs it runs the setup itself: it builds the
  setup's class with its parameterless constructor and runs the method in a
  session of its own, without the class's own `[Before(Test)]` and
  `[After(Test)]` hooks, and TUnit then skips that setup test when its turn
  comes. Exactly one setup test of the test assembly must declare the name:
  with none, or with two, the restore fails with `SESSION_UNAVAILABLE`. A setup
  test that fails skips each of its dependents with the cause `setup-failed`. A class-level `[E2ESession]` does not
  apply to the setup tests of that class.
  A generic setup class is built with the type arguments of its
  `[GenerateGenericTest(typeof(...))]`; with more than one set of type arguments the restore fails
  with `SESSION_UNAVAILABLE`.
- TUnit runs tests in parallel, so the setup test and a test that restores its
  session can start at the same moment, and the setup then runs twice. Put
  `[NotInParallel]` on the class when it must not.
- A restore leaves no page open: call `App.OpenAsync` first. A session holds
  what the browser keeps (cookies, local storage, IndexedDB), not server state.
- An engine without a state capability fails `SaveSessionAsync` and a restore with
  `UNSUPPORTED_CAPABILITY`. `WebEngineAdapter` has it.
- A session lasts one run. It is encrypted with a key held in memory and kept
  under `.e2e/sessions/<run id>`. Derive an `E2ERunFixture` to delete it when
  the run ends.

## The run fixture

A run-level hook calls the `reporters` of `e2e.config.json` when the run ends,
stops the app servers that the tests started when the last test is done (not
when the process exits), and carries the `Filters`, `ChangedSince`, and
`LastFailed` selection (topic `running`). TUnit has no assembly fixture to
register, and a hook that a library declares runs in every project that
references it, so the hook is opt-in by a class: derive a public, non-abstract
class with a public parameterless constructor from `E2ERunFixture` anywhere in
the test project.

```csharp
using E2E.TUnit;

public sealed class AppCommands : E2ERunFixture;
```

- A `[Before(TestSession)]` hook creates every such class of the test assembly
  and starts it before the first test; an `[After(TestSession)]` hook finishes
  it after the last. A project with no such class runs none of it.
- To give the run test filters, override `Filters` (and `ChangedSince`,
  `LastFailed`, `Config`) in the derived class, as in the other frameworks.
- The fixture finds the tests by reflection: every public method of a concrete
  `E2ETest` with a `[Test]`, not `[Explicit]` (a parameterized method is one
  test). `Tags` are the `[Category]` values of the method, its class, its
  enclosing classes, and the assembly. A `[Skip("reason")]` is an outright skip;
  a derived skip attribute decides when the test runs. `--treenode-filter` does
  not narrow what the fixture judges.
- A test the filters left out ends with `Skip.Test(reason)` before its session
  starts, as does a setup test that already ran for a dependent.

## A complete example

```csharp
using E2E;
using E2E.TUnit;

public sealed class LedgerTests : E2ETest
{
    [Test]
    public async Task The_dashboard_links_to_the_transaction_register()
    {
        await Screen.NavigateAsync("/");
        await Expect.That(Screen.GetByRole("heading", "Dashboard")).ToBeVisibleAsync();

        await Screen.GetByRole("link", "Transactions").ClickAsync();
        await Expect.That(Screen.GetByRole("heading", "Transactions")).ToBeVisibleAsync();
    }

    [Test]
    [Category("RealModel")]
    public async Task An_agent_filters_the_register_by_category()
    {
        await Screen.NavigateAsync("/transactions");
        await Agent.ActAsync("filter the register to show only the Groceries category");
        await Agent.AssertAsync("every transaction listed is in the Groceries category");
    }
}
```

`samples/E2E.TUnit.Sample` in the e2e-dotnet repo holds a longer version.

## Run

```bash
dotnet test
dotnet test --treenode-filter "/*/*/*/*[Category!=RealModel]"   # skip the real-model tests
dotnet test --treenode-filter "/*/*/*/*[Category=RealModel]"    # only the real-model tests
```

On .NET SDK 10 and later, `dotnet test` refuses a Microsoft.Testing.Platform
project unless a `global.json` next to the solution opts in:

```json
{ "test": { "runner": "Microsoft.Testing.Platform" } }
```

Without it, the error reads "Testing with VSTest target is no longer
supported". `dotnet run --project MyApp.E2E -- --treenode-filter "..."` needs
no `global.json`.

## Mobile and Windows

`E2E.Mobile.TUnit` holds `MobileAppTest`, and `E2E.WinApp.TUnit` holds
`WinAppTest`. Both derive from `E2E.TUnit.E2ETest`, and topics `mobile` and
`windows` cover their members. TUnit runs base-class hooks first, so each one
installs or opens the app in its own `[Before(Test)]` hook after the session
starts, and `MobileAppTest` makes the shared hosted engine when the engine is created.

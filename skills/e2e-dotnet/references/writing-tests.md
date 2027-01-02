# Writing tests

## Contents

- Pick your framework
- Structure: one class, arrange-act-assert, one behavior
- Cases: what each requirement needs
- Review: before the suite is done
- Fixtures
- Locators
- Expect
- API tests
- Sign-in
- Start near the screen under test
- Popups and windows
- The web context
- Scope a test to targets
- App and screen logs
- Habits

## Pick your framework

A test class derives from an `E2ETest` base class. Its setup, attributes,
model-test marker, and `dotnet test --filter` syntax depend on the
framework; read the guide for yours first:

| Framework | Package | Topic |
| --- | --- | --- |
| NUnit | `E2E.NUnit` | `writing-tests-nunit` ([writing-tests-nunit.md](writing-tests-nunit.md)) |
| xUnit v3 | `E2E.XUnit.V3` | `writing-tests-xunit` ([writing-tests-xunit.md](writing-tests-xunit.md)) |
| TUnit | `E2E.TUnit` | `writing-tests-tunit` ([writing-tests-tunit.md](writing-tests-tunit.md)) |

This topic covers what they share. A test body reads the same in each:

```csharp
await Screen.NavigateAsync("/todos");

// An exact interaction: an empty submit adds nothing.
await Screen.GetByRole("button", "Add").ClickAsync();
await Expect.That(Screen.GetByRole("listitem")).ToHaveCountAsync(0);

await Agent.ActAsync("add a todo with the given title", new ActOptions
{
    Params = new Dictionary<string, object?> { ["title"] = "Write the release notes" },
});

await Expect.That(Screen.GetByRole("listitem")).ToHaveCountAsync(1);
```

The agent drives the flow. Each passing `Agent.ActAsync` records its own
replay checks; a passing `Agent.AssertAsync` or locator matcher checks the
outcome and keeps the preceding actions' recordings when a later step fails.
`Screen` actions are for low-level mechanics under test (like the empty
submit above) or configs with no model; a goal takes its values in
`Params`. Always read "Structure", "Cases", and "Review" next. Every test starts from a
fresh browser context with no page open, so it calls `App.OpenAsync` first.
There is no `describe`, `test.setup`, or tag of e2e's own: grouping, setup, and
categories are the framework's. For a serial group whose members share one
session (the page state of one member is still there in the next), mark an
NUnit fixture `[Serial]` and order its tests with `[DependsOnTest]`. The session
starts with the first member and ends with the group, and a member that fails
skips the rest. xUnit v3 and TUnit have `[Serial]` too (`E2E.XUnit.V3.SerialAttribute`,
`E2E.TUnit.SerialAttribute`): order xUnit tests with a `[TestMethodOrderer]` and
TUnit tests with `[NotInParallel]` and `[DependsOn]`.

## Structure: one class, arrange-act-assert, one behavior

Write every test so a failing name says what broke.

- **One test class per feature.** Name it after the feature (`TodosTests`,
  `CheckoutTests`) and put every test for it inside, with the setup those
  tests share (NUnit `[SetUp]`, xUnit v3 `InitializeAsync`). A file holds
  one feature. Split a class only to share a setup or an attribute with
  some of its tests.
- **Arrange, act, assert in order.** In the class, put the shared `const`s
  and fields first, then the setup, then the tests. Inside a test, keep
  arrange, act, and assert apart with a blank line:
  - **Arrange:** reach the starting state through the framework's setup,
    `App.OpenAsync` on the screen's path, or data from the app's API. End UI
    setup with a wait (`locator.WaitForAsync()`, `Agent.WaitForAsync()`) so
    setup fails there and a failure later in the test keeps the setup
    `Agent.ActAsync` recordings.
  - **Act:** pursue the test's one goal. Start with one `Agent.ActAsync`
    call that spells out the required fields, choices, buttons, and order.
    Split it only when a later step needs a known screen state, when a
    long flow risks the `MaxSteps` or `MaxModelCalls` budget, or when a
    failure in the middle needs its own step boundary: explain why in a
    comment and wait for the intermediate screen state. Before leaving a
    screen or calling `Agent.AssertAsync`, wait for the required state.
  - **Assert:**
    - Put every `Expect.That`, `Expect.Poll`, and `Agent.AssertAsync` here,
      with nothing after them.
    - Never assert mid-way: wait on a narrowed locator instead, such as
      `balance.Filter(hasText: new Regex(@"^\$10\.00$")).WaitForAsync()`
      (an anchored `hasText` on a leaf status or value node; use
      `Filter(has: Screen.GetByText(name))` for exact row matching),
      `Screen.GetByRole("switch", "Lock card", new RoleOptions { Checked = true }).WaitForAsync()`,
      or `heading.WaitForAsync(new LocatorWaitForOptions { State = WaitForState.Hidden })`
      after an earlier positive wait (`Hidden` passes at once on zero
      matches, a typo included, and still keeps the earlier `ActAsync`
      recordings when a later step fails).
    - Never move a pre-reload or pre-navigation check past the reload or
      navigation: split the earlier phase into its own test. Never stash a
      one-shot read (`IsVisibleAsync`, `IsEnabledAsync`, `CountAsync`,
      `InputValueAsync`, `TextContentAsync`, `GetAttributeAsync`) mid-flow
      in a local variable just to assert it at the end: leave a
      precondition as a `WaitForAsync()` alone, split the earlier phases so
      retrying matchers run on the live screen, or use `Expect.Poll(...)`.
      When a computed arrange precondition is missing, throw directly
      instead of inventing a fallback value.
    - On a zero-match timeout, a wait reports `LOCATOR_NOT_FOUND` and a
      check `ASSERTION_FAILED`; two matches throw `LOCATOR_AMBIGUOUS` on
      either.
- **One behavior and one goal per test.** The name states one outcome
  (`Marks_a_todo_as_done`, not `Adds_and_completes_a_todo`). Several
  assertions that check that one outcome are fine; a second behavior is a
  second test that arranges its own starting state. Never undo an action
  before asserting its effect (returning to the starting value hides a
  no-op), and never leave a screen before checking what the test promised
  on it.
- **Prove the change on the changed record.** Ask what wrong behavior would
  still pass (a no-op, a deleted row, the wrong row, an unsaved reload).
  Pick an end value the start cannot show, write expected values as
  literals, and scope checks to the record's row, card, or dialog (never
  `First()`). When persistence is part of the promise, wait for the
  confirmation, reopen the screen afresh, and compare against the inputs
  (and read the record again by id from the API when there is one). Check
  only the promised behavior; the name claims only what the assert checks.
- **Act on the second item shown, never the first.** When a test removes,
  edits, renames, completes, or toggles one item of a list (a row, a line,
  a card), its arrange block adds two items, and its act picks the second
  item the list shows. In a list that shows the newest item first, that is
  the item added first. Its assert block then checks that the first item is
  still there, unchanged. An app that always changes the first row passes a
  test that acts on the first row.
- **Refusals and multi-user delivery.** When a refusal promises no persisted
  write, wait for the refusal message (or assert it in its own test), reopen
  after an independent readiness wait, and assert the records stayed
  unchanged; put a follow-up retry in its own test. For recipient delivery,
  keep a separate recipient session open and scope the checks to the
  run-unique message (and the history after a reopen, if promised).
- **Each test owns its starting state and passes alone.**
  - **Client vs. server state:** every test starts from a fresh browser
    context, so nothing the browser keeps leaks from an earlier test. On an
    Android or iOS target, reset with `Context.Storage.ClearAsync()` and `App.OpenAsync()` (topic
    `mobile`).
  - **Server data:** create the records a test needs in the framework's
    setup with a run-unique name (`Guid.NewGuid()`), take the id from a 2xx
    response before asserting the exact status, and delete the record in the
    teardown, which runs after a failure too. A `try`/`finally` around the
    creation and the rest of the setup cleans up a partial setup once you
    hold a usable id. Even when a test deletes its record, keep the teardown
    and accept `404`, so an earlier failure never leaks. Guard the teardown
    with the id (or a `created` flag), so a setup that failed before it
    created anything touches no shared state. Without a test API, seed through
    the UI in the setup and delete through the UI in the guarded teardown;
    never clean up at the end of a test body.
  - **No coupling or unwaited branching:** never chain tests across shared
    state, never use `[Serial]` to hide coupling, and never branch or skip
    on `IsVisibleAsync()` or `CountAsync()`, which do not wait. Every test
    must pass when run alone, by its filter, twice in a row.
- **Name and reuse what the tests repeat.** Check the existing tests,
  helpers, and page objects first and reuse or extend them instead of
  duplicating setup. Define a repeated selector input, value, or prompt once
  as a `const` (or a feature-local helper class as the tests grow) and keep
  a single-use one inline; bind a repeated locator to a local variable. Pass
  variables to prompts in `Params` (`Values.Unique(...)` for a fresh value
  typed into a field, so the replay cache hits; plain values for choices and
  targets).
- **Prefer `Agent.ActAsync` when a model is configured.** When
  `e2e.config.json` configures a model, or code sets a model or a custom
  executor (`AgentOptions.Executor`, `E2EConfig.WithExecutor`; the JSON file
  cannot hold an executor), on the default agent (or on a named agent under `agents`, picked as topic `agent`
  explains), default to `Agent.ActAsync` for user flows (forms, buttons,
  list and CRUD mutations, navigation, sign-in, with the values in
  `Params`), and do not avoid it on a new user flow merely because an
  `[E2ESetup]` test or a sign-in helper uses `Screen` actions. Pair it with
  verifying checks at the end: a passing `ActAsync` records its own replay
  checks and replays without new model calls (a model-backed judgment such as
  `Agent.AssertAsync` reuses its recorded checks when the observation matches,
  and calls the model otherwise). Reserve `Screen`
  actions for low-level mechanics that are themselves under test (the
  empty submit in the example above, a keyboard shortcut, a drag offset), a
  sign-in setup test, or a project with no model configured. Use `Expect`
  for exact values, counts, or field states; use `Agent.AssertAsync` alone
  when the screen shows the full semantic or visual outcome, and pair a
  deterministic `Expect` when exact phrasing or state must also hold
  (topic `debugging`, "Flaky tests"). `Expect.Poll` and a plain-value check
  confirm nothing; a passing locator or engine matcher,
  `locator.WaitForAsync`, `Agent.AssertAsync`, or `Agent.WaitForAsync` after
  an act keeps its recording when a later step fails.

```csharp
public sealed class TodosTests : E2ETest
{
    private const string Title = "Write the release notes";
    private const string Other = "Book the venue";
    private const string AddTodo = "add a todo named {title}";

    [Test]
    public async Task Marks_a_todo_as_done()
    {
        var todo = Screen.GetByRole("checkbox", Title);
        await Screen.NavigateAsync("/todos");
        await Agent.ActAsync(AddTodo, new ActOptions
        {
            Params = new Dictionary<string, object?> { ["title"] = Other },
        });
        await Agent.ActAsync(AddTodo, new ActOptions
        {
            Params = new Dictionary<string, object?> { ["title"] = Title },
        });
        await todo.WaitForAsync();

        // The second todo shown: this list adds new todos at the end.
        await Agent.ActAsync("mark {title} as done", new ActOptions
        {
            Params = new Dictionary<string, object?> { ["title"] = Title },
        });

        await Expect.That(todo).ToBeCheckedAsync();
        await Expect.That(Screen.GetByRole("checkbox", Other)).Not.ToBeCheckedAsync();
        await Expect.That(Screen.GetByRole("status", "Remaining")).ToHaveTextAsync("1 remaining");
    }
}
```

The bad version of a list mutation adds `Other`, then `Title`, and acts on
`Other`, the first item shown: an app that always acts on row 1 passes it.
The good one above acts on `Title`, the second, then checks that `Other`
is unchanged.

For the replay cache (topic `agent`), a passing `ActAsync` records its own
replay checks; a passing locator or engine matcher, `locator.WaitForAsync`,
`Agent.AssertAsync`, or `Agent.WaitForAsync` after it keeps the recordings of
the `ActAsync` calls that finished before the check started when a later
step fails, across all clients in the test (await concurrent actions before
the final check). `Expect.Poll` and a plain-value check confirm nothing, so
end with a locator check too. When the test fails, every goal after the last
passing confirmation calls the model again on the next run: the arrange block's
closing wait keeps the setup goals cached while you fix the act or the
assertions.

## Cases: what each requirement needs

List the cases before writing tests: one happy path per requirement misses
most regressions. For each sentence of the requirement, add every case below
that applies, each as its own test with its own arrange steps.

- **A limit it states:** the largest and the smallest allowed value, the
  first value outside each end, and empty, whitespace-only, zero, and
  negative input where a value is required.
- **A rule that compares records** ("already exists", "at most N"): break it
  with a record the test created, not only with seeded data.
- **A row action:** keep the two-item minimum from "Act on the second item
  shown" (unless the requirement is about position 1), adding a third row
  where the list allows when both neighbors need checking. Repeat each row
  action available in that view with each view control on that list
  (filter, sort, search) switched on alone, acting on the second row shown
  after the control hides or moves an earlier row.
- **A reversible action** (tick, favorite, lock): one test does it, another
  starts from the done state and undoes it.
- **A sum, count, or progress line:** at least three counted items with
  different values, plus one in an excluded state when the figure excludes
  any.
- **A view control** (filter, sort, search): for a filter or search, a list
  where every item matches, one where none does, and a mixed one; for a
  sort, create the records out of that order.
- **A rejection** (a refused form, a failed sign-in): the message, and
  that the state the refusal protects held, such as no record created or
  changed, or protected content still gated. For each, add a test where a
  valid try follows the rejected one.
- **A state it says is kept or ended** (saved, signed out, removed): in its
  own test, wait for confirmation, reload or reopen afresh, and check it
  there; for a signed-out or removed state, also open the screen that
  needed it.
- **A fixed set** (the seeded items, the options of a select): compare the
  whole rendered list (`ToHaveTextAsync([...])` when order is promised, or
  sorted copies when only membership is promised), and run one test per
  member with the framework's parameterized test (`[TestCase]`,
  `[Theory]`, or `[Arguments]`) when each member has behavior to exercise,
  never only the first two.

## Review: before the suite is done

Reread every file as its reviewer and fix what you find.

- **Setup written twice:** extract to a helper or a base class with typed
  parameters (per Structure).
- **A CSS selector, test id, or `WebContext.EvaluateAsync` read** where a role,
  label, or text locator and matcher can observe the state (keeping
  `Expect.Poll` for computed CSS or DOM values no matcher reads): use the
  accessible locator and matcher.
- **An assertion another row could satisfy:** scope it to the named row or
  card (`ToHaveTextAsync`, `ToBeCheckedAsync`, `ToHaveCountAsync(0)`, per
  Structure).
- **A rejection checked by its message or a count alone:** verify the
  protected state per Structure (list-form `ToHaveTextAsync` when order is
  promised, sorted copies when order can vary).
- **A persisted change checked only on the screen that made it:** add a
  reload or reopen test (per Structure).
- **An opaque value the app assigns** (order number, generated id,
  timestamp): read it from the screen rather than guessing a formula; when
  the requirement specifies a calculation, assert the expected literal from
  the inputs.
- **A test that needs another to run first, or changes records another
  test reads:** give it its own records (per Structure).

## Fixtures

Members of `E2ETest` in every framework:

- `Screen` also has `BackAsync` (with an optional `ActionOptions` whose `Timeout` bounds the call), `ScreenshotAsync(label, new AppScreenshotOptions { FullPage, Clip })`, and
  `StartRecordingAsync`/`StopRecordingAsync`, which were on `App` before: their steps are `screen.back`,
  `screen.screenshot`, `screen.startRecording`, and `screen.stopRecording`. A desktop screen refuses `BackAsync`
  (`UNSUPPORTED_CAPABILITY`).
- `App`: `OpenAsync()` (opens the app at its target URL, or keeps a running app's page and brings its first tab or window forward; overlapping opens, closes, and first-screen navigations run in order; `OpenAsync(new AppOpenOptions { Restart = true })` opens it again keeping cookies and storage; `AppOpenOptions.Timeout` is the deadline of that open, the lifecycle timeout by default), `CloseAsync` (on the web, closes every tab and keeps the browser context with its cookies, storage, routes, and scripts; screen reads then fail with `APP_NOT_OPEN` and `WindowScreen.IsClosedAsync()` is true until `OpenAsync()` opens the app on the same first screen; an Electron app quits and keeps its data for the next `OpenAsync()`; an engine that cannot close its app fails with `UNSUPPORTED_CAPABILITY`), `RestartAsync`, and
  `BaseUrl` (the target URL with the run's port and no trailing slash, so
  `$"{App.BaseUrl}/api/users"` joins with one slash; null when the target
  declares no `app.url`). `Screen.NavigateAsync(path)` opens a path or URL (a path resolves against the target URL), and on the web opens a fresh tab after `App.CloseAsync`. A screen read, action, or `NewScreenAsync` before `App.OpenAsync()` fails with `APP_NOT_OPEN`. `NavigateAsync` fails with `ACTION_FAILED` when the response is `204 No Content` or starts a download, and, on the web, when the browser cannot load the page, such as for an untrusted certificate; a server that does not answer is `APP_UNREACHABLE`.
  On the web, `NavigateAsync` and the initial navigation of `App.OpenAsync()` wait for `DOMContentLoaded` by default, so a stalled image does not hold them, and then wait up to 150 ms for a document's external async scripts to settle while counting the page's own history changes from `DOMContentLoaded` on; `Screen.BackAsync()` and `WebContext.ReloadAsync()`/`ForwardAsync()` wait for `load`.
  `NavigateAsync`
  and the agent's navigate step admit only `http:`, `https:`, and the exact
  `about:blank`; any other scheme is `POLICY_DENIED`. `RestartAsync` keeps
  cookies and storage and reopens the target URL inside its own step, so the
  report shows `app.restart` alone, with no `app.open` after it.
- `Context.Storage` (the test's own context, as on a launched one): `GetAsync()` reads the
  storage as one `Blob`, `SetAsync(blob)` replaces it, and `ClearAsync()` drops it. `SetAsync` and `ClearAsync`
  close the app and leave it closed, so call `App.OpenAsync()` to start again. Their steps are
  `context.storage.set` and `context.storage.clear`. `ClearAsync` is
  `UNSUPPORTED_CAPABILITY` with `Connect.ReconnectEndpoint`, an
  attempt-scoped `Browser` provider, an engine with no reset, and on desktop (`macos`, `windows`). `Screen.ScreenshotAsync(label)` returns the
  absolute path of a screenshot artifact under `screenshots/`. It
  shows the screen as drawn: nothing is painted over, after a `Secret` fill too,
  so a secret the app renders in plain text is in the image, and the report
  marks a screenshot `redaction: "incomplete"`. `FullPage = true` captures the whole
  scrollable page (web and Electron) and
  `Clip = new ScreenshotClip(x, y, width, height)` one rectangle in CSS pixels
  from the viewport's corner, or the page's with `FullPage`; `Expect.That(Screen).ToHaveScreenshotAsync`
  takes the same two on a `ScreenScreenshotOptions`, a locator takes neither. A locator's match is scrolled into view before every capture, and one larger than the viewport is compared whole on the web and Electron. An element that an animation moves can't be cropped or masked: the failure names it; compare a container that holds still, use `MaskRegions`, or stop the animation. A `Mask` there also covers a hidden match that keeps its box, unless it is inside a frame. `MaskRegions = [new ScreenshotClip(x, y, width, height)]` paints over rectangles no locator reaches, such as part of a canvas, in `MaskColor`; they are measured as `Clip` is, from the viewport's corner or the page's with `FullPage`, never from the clip's or the locator's box. The config key `expect.toHaveScreenshot` (`threshold`, `maxDiffPixels`, `maxDiffPixelRatio`, `scale`) sets the tolerance and scale every call starts from; a call's `Threshold` and `Scale` replace them, and a call that sets `MaxDiffPixels` or `MaxDiffPixelRatio` uses neither of the config's. A stored screenshot sits at `<test file>-snapshots/<name>-<target>-<os>.png`; `snapshotPathTemplate` in `e2e.config.json` moves it (tokens `{testFilePath}`, `{testFileDir}`, `{testFileName}`, `{arg}`, `{target}`, `{platform}`, `{ext}`; it needs `{arg}`, ends with `{ext}` or `.png`, stays inside the project). On a machine with no stored screenshots of its own, `ignoreSnapshots: true` in the config or `E2E_IGNORE_SNAPSHOTS=1` passes every `ToHaveScreenshotAsync` without comparing. `E2E_UPDATE_SNAPSHOTS=1` also replaces a stored file that is not a readable PNG, such as an unpulled Git LFS pointer, except for `.Not` or when the file cannot be read from disk. `Screen.StartRecordingAsync(new RecordingOptions { Name = "dialog" })`
  records one span of the screen and `Screen.StopRecordingAsync()` returns its videos
  (`RecordedVideoFile.Path` or `RecordedVideoLink.Url`), one per page on the
  web when the page was replaced meanwhile. One recording at a time (a second
  start, or a stop with none running, is `INVALID_ARGUMENT`), and none while the
  test's `video` records (`UNSUPPORTED_CAPABILITY`: leave `video` off for the
  test). Like the test's video, it masks nothing.
- `Agent`: `ActAsync`, `AssertAsync`, `WaitForAsync`, `ExtractAsync<T>`
  (topic `agent`).
- `Screen`: the locators below.
- `Expect`: `Expect.That(locator, message?)`, `Expect.That(screen, message?)`, `Expect.That(WebContext)`, `Expect.Soft(locator)`, `Expect.Soft(screen)`, `Expect.Poll(read)`, `Expect.That(block).ToPassAsync()`.
  A soft locator matcher also keeps `LOCATOR_AMBIGUOUS` as a failure.
- `WebContext`: URL, title, cookies, viewport, raw keyboard and mouse, offline
  (`SetNetworkAsync`), and responses (below). On `E2ETest` it is the `WebContext` property.
- `Secrets.Get(name)`: a `Secret` from the config. `Credentials.User(name)`:
  an account from `E2E_USER_<NAME>_USERNAME` and `_PASSWORD`. Service code
  (`Define.DefineService`) reads both while it starts and while it stops:
  `Secrets.Current.Get(name)` for a secret, `Credentials.User(name)` for an account.

Guard a teardown (NUnit `[TearDown]`, xUnit v3 `DisposeAsync`) with the id
or a `created` flag (or clean up only what this attempt wrote), so a skipped
attempt, or one that failed before it mutated anything, never touches shared
state. To route tests across same-platform targets
(such as desktop and mobile viewports), mark the tests with the framework's
category or trait and run each target with `E2E_TARGET=<name>` and that
category filter, rather than sniffing the viewport width or the time zone in
the setup and skipping: that boots every test on every target and turns a
misconfigured target into a green skip.

Full reference: docs/api/E2E/E2EFixture.md, docs/api/E2E/App.md.

## Locators

- Queries, in order of preference: `GetByRole(role, name)` first (the second
  argument is the accessible name the app renders), then `GetByLabel`,
  `GetByPlaceholder`, `GetByText`, `GetByDisplayValue`, and `GetByTestId` last.
  For visible text in an unlabelled list item or status, use
  `GetByRole("listitem").Filter(hasText: message)` or scope a
  `GetByText(message)` query to the right part of the screen.
- For a collection check, start at the owning list or table and query only
  its items or rows. Wait for the list or table to finish loading before
  reading it. When the requirement names the whole collection, check every
  row in that container, duplicates included. Check order only when
  required: if the order can change, sort copies before comparing the
  complete observed and expected lists (see Reads and Expect below).
- Text matches are **exact by default**. Pass `exact: false` for a
  case-insensitive substring, or a .NET `Regex`. On the web a `Regex` runs in
  the page as the JavaScript regular expression of the same pattern (its
  `IgnoreCase`, `Multiline`, and `Singleline` options travel as flags), over
  the raw text rather than whitespace-normalized text, so write a pattern both
  syntaxes read the same way: no `\z` or `\A`. A missed query makes a negated
  assertion pass, so check it positively.
- `GetByText` returns the innermost match, so a container echoing its child
  does not count twice. `GetByLabel` does too wherever a node's name is its
  label; on a web page and Electron it matches the `aria-label`,
  `aria-labelledby` target, and `<label>` text instead, skips a button named by
  its own text, and returns every node a label names, parent and child alike. On a web page, `GetByText` matches
  the DOM text only: the `<label>` answers, not the control it names, and a
  placeholder, a title, or an `aria-label` is no text. On a device or a desktop
  app, `GetByText` matches the text a node shows, and its name only when it
  shows none, so use `GetByLabel` for a name.
- Roles follow HTML-AAM, and `img` aliases `image`. An `<img alt="">` is
  decoration and matches nothing. `role="presentation"` and `role="none"` are
  ignored on a focusable element or one with a global ARIA attribute. Only
  content roles (button, link, cell, heading, tab, option, and the like) are
  named by their text, so `GetByRole("group", "More")` misses a `<details>`; a
  table is named by its `<caption>`, a fieldset by its `<legend>`, a figure by
  its `<figcaption>`, and a table with no caption by its `summary`. An
  image-map `<area href>` is a `link`, and a `<datalist>` a `listbox`. A
  `status`, `alert`, or `listitem` with no label has an empty name to a
  locator, though the tree shows it by its text, and so does an element out
  of the accessibility tree. A descendant with a role of its own adds only its label:
  a tab holding `Inbox <span role="status">3</span>` is `Inbox`. A node with no
  name reports `Name` null.
- `RoleOptions` adds `Checked`, `Disabled`, `Selected`, `Expanded`,
  `Pressed`, and `Level`. A `Checked` or `Pressed` query skips a mixed node
  (an indeterminate checkbox or radio under a checked role, or
  `aria-checked`/`aria-pressed` of `mixed`) for either value. On the web and in
  Electron, `Checked` and `Disabled` read the matched element's own state: an
  icon inside a disabled button matches `Disabled = false`, though
  `IsDisabledAsync()` on it reads the button. A meter inside a radio keeps its
  own value in `InputValueAsync()`.
- Narrow with `Filter(text)` (a case-insensitive substring, unlike a query),
  `Filter(locator)`, or `Filter(hasText:, hasNotText:, has:, hasNot:)`, which
  needs at least one (an empty `Filter()` is `INVALID_LOCATOR`). Pick with
  `First()`, `Last()`, or `Nth(i)` when the order is the point. `a.Or(b)`
  matches either, still strict: add `First()` when both may match. A locator
  also offers every query, scoped to its matches' descendants.
- **Exactly one match** per action, read, or assertion: a locator resolves when
  it is used. Two fail with `LOCATOR_AMBIGUOUS`; none fails with
  `LOCATOR_NOT_FOUND`. Any number is fine for `ToHaveCountAsync`, a negated matcher such as
  `.Not.ToBeInViewportAsync()` (zero matches pass),, list-form
  text matchers, `CountAsync`, `AllAsync`, and `AllTextContentsAsync`.
- `screen.Locator(css)` and `screen.FrameLocator(css)`, where `screen` is
  `((WindowScreen)Screen).Members<WebScreenMembers>()` (on every tab's screen
  too; `WebContext.Locator` is on the context too), reach a control a role, label, or text query cannot name, and an
  iframe. Use a selector only when those can't find the element. A plain
  query never enters an iframe. `screen.Locator(css, new BrowserLocatorOptions { Within = row })`
  runs the selector inside another locator (Playwright's `row.locator(css)`);
  a position in the selector applies to the matches of every `Within` match
  together. `FrameScreen.Locator` takes no options.
  A `role=` selector with `[checked]` or `[selected]` reads the control's native
  state, not a getter the page defines on it. So do `GetByRole` with `Checked`
  or `Selected`.
  Text, role, label, placeholder, test-id, display-value, `Visible`, and
  raw-selector queries match in Playwright's utility world, past a getter the
  page defines on an element (a button input's `value`), in a document with a
  closed shadow root too, where they search the content attached with
  `attachShadow` (a raw selector still searches the light DOM and open roots
  only). A page that replaces or deletes the browser's own prototype getters
  before the in-page engine runs can still change the match. On Firefox and
  WebKit a query is matched and read apart from the page's scripts, and falls
  back to the page's main world, where such getters decide it, only for a closed
  shadow root that world cannot search, or when the page takes a new document
  while a locate that needs element handles (in a frame, `displayValue`, an
  exact label) is reading.
- `Visible = true` (on `TextMatchOptions` or `RoleOptions`) drops nodes the
  page hides (a closed drawer) before the exactly-one rule, as
  `ToBeVisibleAsync` reads visibility: `display: none`, `visibility` other than
  `visible`, `content-visibility: hidden`, a closed `details` body, and
  everything inside a hidden `<iframe>`. A `display: contents` element around a
  `<slot>` is visible when an element assigned to the slot is, where Playwright
  calls it hidden. A checkbox or radio with no size is hidden, though a role
  query still finds one its label draws. An `aria-hidden` node that paints is
  visible, as upstream, but the tree leaves it out, so role queries and the
  agent never see it. On the web, inert content, such as the page behind a
  modal `<dialog>`, still matches a role query, as in Playwright, though
  `Screen.TreeAsync()` leaves it out (see Inert content in
  docs/reference/web.mdx). The web tree lists what
  `aria-owns` names under its owner, unless that element sits in a hidden,
  inert, or `aria-hidden` part of the page. On a device or a desktop app a role query skips every node
  the engine marks hidden, which can include one scrolled out of view (see
  Visibility in `mobile.md` and `macos.md`); `GetByText` and `GetByTestId` still
  match it. Unlike upstream, any other box with no size reads as visible.
- On the web a `contenteditable` editing host, the root a TipTap, ProseMirror,
  Lexical, or Slate editor renders into, is a `textbox` for the agent. Its
  value is its text as rendered, so `ToHaveValueAsync`, `InputValueAsync`, and
  `FillAsync` work on it; an empty editor reads `""`. In observations, it is
  named by its `aria-label`, `placeholder`, `aria-placeholder`, or the
  `data-placeholder` its editor paints. Strict `GetByRole()` queries and `ToHaveAccessibleName()` ignore
  `placeholder`, `aria-placeholder`, and `data-placeholder` (matching Playwright), so they read only `aria-label`,
  `aria-labelledby`, or `title`. `GetByRole("textbox", name)` finds a host
  only with `role="textbox"` on it, as upstream's does; reach a bare host
  with `GetByLabel` or `GetByTestId`, since a name taken from
  `data-placeholder` goes once the editor has content.
- `GetByDisplayValue` never matches a checkbox or radio.

### Actions

`ClickAsync` (and `TapAsync`), `DoubleTapAsync` (and `DblClickAsync`),
`SecondaryTapAsync`, `LongPressAsync`, `HoverAsync`, `DragToAsync(target)`,
`SwipeAsync`, `FillAsync` (a string or a `Secret`; a null string fails with `INVALID_ARGUMENT`), `PressSequentiallyAsync`,
`PressAsync`, `CheckAsync`, `UncheckAsync`, `ClearAsync`, `SelectOptionAsync`,
`FocusAsync`, `BlurAsync` (web only), `SetInputFilesAsync`, and
`ScrollIntoViewAsync`. Each waits up to the action timeout for exactly one
enabled, visible match. `UncheckAsync` on a checked native radio (on a device, any radio) fails with
`ACTION_FAILED`. On the web, `FillAsync` or `ClearAsync` on a checkbox, or
`FillAsync` of nonnumeric text into a number input, fails with `ACTION_FAILED`
(`NOT_ACTIONABLE` in the cause), and `SetInputFilesAsync` with several files on
an input without `multiple` fails with `INVALID_ARGUMENT`. On Chromium, a
file-chooser button gives a browser on another machine the same file contents,
times, and folder paths as a file input does. On Firefox and WebKit a folder is
sent by content on this machine too, through either control, and holds at most
50 MB. `CheckAsync` and
`UncheckAsync` read the state again before the click and click nothing when the
app already set it. When either closes its own popup tab, it succeeds on
Chromium and WebKit for a native checkbox or radio that ends in the wanted state,
and fails with `ACTION_FAILED` on Firefox, or on a custom ARIA `checkbox`,
`switch`, or `radio` control in every browser: use `ClickAsync()` there. `PressSequentiallyAsync` types into the editable `<body>` of
an iframe editor once its frame has focus. `ClickAsync` and `DblClickAsync` mark the action with
`TapPointer.Mouse`, so a touchscreen-emulating engine sends a mouse click for
them while `TapAsync` and `DoubleTapAsync` send touch input. With touchscreen
emulation on a web or Electron target, `TapAsync()`, `DoubleTapAsync()`,
`CheckAsync()`, `UncheckAsync()`, `LongPressAsync()`, `DragToAsync()`,
`SwipeAsync()`, and point touch actions send touch input; `DragToAsync()` and
`SwipeAsync()` wait for the element to stop moving, split long swipes into
drags of at most `0.65` of the target, and each drag takes `SwipeOptions.Duration`.

More: docs/reference/test-behavior.mdx, "Actions details".

### Reads

`TextContentAsync`, `InputValueAsync`, `GetAttributeAsync`, `IsEnabledAsync`,
`IsDisabledAsync`, `IsCheckedAsync`, and `BoundingBoxAsync` wait for one match
until the action timeout, then read once with no retry for a value.
On web, an `<input>` of type `submit`, `button`, or `reset` reads its `value`,
the caption it shows, as its text.
On web, as in Playwright, the box of a stroked SVG shape includes its stroke, so
a horizontal `<line>` with `stroke-width="12"` is 12 pixels tall.
An attribute name matches in any letter case, as in a page:
`GetAttributeAsync("tabIndex")` reads `tabindex`. A name the document keeps in
mixed case, such as an SVG `viewBox`, has to be written that way.
`ToHaveAttributeAsync` matches the name the same way.
`IsVisibleAsync`, `IsHiddenAsync`, `CountAsync`, `AllAsync`, and
`AllTextContentsAsync` answer from the current screen at once.
`AllTextContentsAsync()` reads every current match's text without waiting;
zero matches is an empty list, as for `AllAsync()`. Scope the read to the
list or table you are checking: a single read covers the whole list only if
all rows are present at once. Wait for the page to confirm that loading
finished (`Screen.GetByText("Items loaded").WaitForAsync()`), since a single
read can miss rows in a paginated or virtualized list. Use
`ToHaveTextAsync([...])` when order matters; for a complete list of exact,
normalized strings in any order, compare sorted copies with `ToEqual`, so
every occurrence counts (see Expect below).
`ScreenshotAsync(label)` waits for one visible match, scrolls it into view, and
returns the absolute path of the engine's screenshot cut to the part of its box
inside the viewport (an attempt artifact under `screenshots/`, at the
same pixel density as `Screen.ScreenshotAsync`). Its box and the viewport must hold
still across the capture, and a match the page moves out is scrolled back. It
fails with `LOCATOR_NOT_FOUND` for no visible match in the action timeout,
`LOCATOR_AMBIGUOUS` for several, and `UNSUPPORTED_CAPABILITY` when the engine
takes no screenshots or writes a file that is not a PNG. Use a matcher
when a value has to settle. `WaitForAsync` waits for a state (`attached`,
`detached`, `visible`, `hidden`).

More: docs/reference/test-behavior.mdx, "Reads details".

Full reference: docs/api/E2E/Locator.md, docs/api/E2E/Screen.md, docs/api/E2E/TextMatchOptions.md, docs/api/E2E/RoleOptions.md.

## Expect

`Expect.That(locator)` polls until the assertion timeout, then fails:
`ToBeVisibleAsync`, `ToBeHiddenAsync`, `ToBeInViewportAsync`, `ToBeAttachedAsync`,
`ToBeEnabledAsync`, `ToBeDisabledAsync`, `ToBeEditableAsync`, `ToBeEmptyAsync`, `ToBeCheckedAsync`,
`ToContainTextAsync`, `ToHaveTextAsync`, `ToHaveValueAsync`,
`ToHaveCountAsync`, `ToHaveAttributeAsync`, `ToHaveClassAsync`, and more. `aria-disabled` counts
only on a role that supports it, such as `button`, `link`, `textbox`, or
`option`, so a `<div>`, a `<li>`, or an `<a>` without `href` stays enabled. The
`aria-disabled` chain follows slots. `.Not` inverts a
matcher. A negated matcher passes on the first read that satisfies the
negation, and fails when none does before the timeout. A negative
`ToHaveCountAsync` count (and a negative `ToHaveLength`) is
`INVALID_ARGUMENT`, negated too. `ToHaveTextAsync` compares the whole normalized text,
`ToContainTextAsync` a substring or `Regex`. List forms:
`ToHaveTextAsync(["Alpha", "Beta"])` needs exactly those matches in order;
`ToContainTextAsync(["Alpha", "Beta"])` needs each entry in a distinct match,
in order, extra matches allowed. Both list forms check order. To check a
complete list of exact, normalized strings in any order, read every row in
the intended list with `AllTextContentsAsync()` and compare sorted copies
with `ToEqual`. Each string must appear the expected number of times; this
comparison rejects extra rows and does not match substrings or regular
expressions.

On a windowed screen, `Expect.That(screen).ToHaveTitleAsync(TextMatch, timeout?)`
polls the screen's title on browser tabs, Electron windows, and desktop windows.
`Expect.That(screen).ToHaveURLAsync(string or Regex, ignoreCase?, timeout?)` polls
the URL on browser tabs and Electron windows (a desktop window is
`UNSUPPORTED_CAPABILITY`). On a locator, `Expect.That(locator).ToHaveClassAsync(TextMatch, timeout?)`
polls the match's `class` attribute on an engine that exposes DOM classes (web
and Electron; desktop locators are `UNSUPPORTED_CAPABILITY`): a string is the
whole normalized class list, and an element with no `class` attribute matches no
string, `""` included. `Expect.That(WebContext)` has the older forms of all three.

`AllTextContentsAsync()` does not wait. Wait for the page to confirm that the
current list finished loading: polling the rows alone can pass before the
final batch arrives, and a single read can miss rows in a paginated or
virtualized list.

```csharp
var rows = Screen.GetByRole("list", "Items").GetByRole("listitem");
await Screen.GetByText("Items loaded").WaitForAsync();
var actual = await rows.AllTextContentsAsync();
Expect
    .That(actual.Order(StringComparer.Ordinal))
    .ToEqual(new[] { "Beta", "Alpha" }.Order(StringComparer.Ordinal));
```

On a device, a node whose centre the soft
keyboard covers is hidden for `ToBeVisibleAsync` and `ToBeHiddenAsync`, except the keyboard's
own keys, suggestion bar, and dock, the focused field, and a container with a
child still showing (topic `mobile`).

In `ToMatchObject`, use `Expect.StringMatching(new Regex("^paid$"))` to test a
string; a bare `Regex` there expects a `Regex` with the same pattern and
options. You can reuse an `Expect.StringMatching(...)` across fields and
`Expect.Poll` reads: each comparison starts at the beginning. `ToEqual`
compares a dictionary (`Map`) or set (`Set`) entry by entry: each entry needs
its own match in the other collection, in any order; a dictionary (`Map`) or
set (`Set`) subclass can equal its base type when their entries match.

More: docs/reference/test-behavior.mdx, "Expect details".

## API tests

`Request` on an `E2ETest` (or `Context.Request`) is the HTTP fixture: a path resolves against the target's `app.url`, an absolute `http`/`https` URL goes where it names, and each call is a `resource` step bounded by `actionTimeout` and the test or hook budget. `GetAsync`, `PostAsync`, `PutAsync`, `PatchAsync`, `DeleteAsync`, `HeadAsync`, and `FetchAsync` return a `Response` once the headers arrive, with `Status`, `Ok`, `StatusText`, `Url`, `Redirected`, `Headers.Get()`, `Headers.GetSetCookie()`, `Body`, `Clone()`, `BytesAsync()`, `TextAsync()`, `JsonAsync<T>()`, `BlobAsync()`, and `FormDataAsync()` (urlencoded or multipart, with `FormDataEntry` values). `Redirected` is true when at least one redirect hop was followed, even when a redirect loop returns to the requested URL. Read the body once, or `Clone()` the response first; an unread body is cancelled when the attempt ends. Check a 2xx with `Expect.That(response).ToBeOK()`. It sends no browser cookies and keeps none between calls: pass a token or cookie in `Headers`.

`APIRequestOptions` has `Json` (JSON-safe objects, with `content-type: application/json`), `Body` (an `HttpContent`: `StringContent`, `FormUrlEncodedContent`, `MultipartFormDataContent`, `ByteArrayContent`, or `StreamContent`; a stream is sent once and disposed when the call fails or is cancelled), `Headers` (a dictionary or ordered list of pairs; values are `RequestHeaderValue` — strings, integers, booleans, or default for `undefined`; a null header value does not compile; repeats join with `, ` or `; ` for cookie), `Params` (entries of `RequestParamValue`) or `Query` (a raw query string), `Timeout` (`TimeSpan`; zero means no own timeout), `Redirect` (`RequestRedirect.Follow`, `Manual`, or `Error`), `Referrer` and `ReferrerPolicy` (`RequestReferrerPolicy`), `Cache` (`RequestCache`), `Integrity` (a base64 digest list such as `sha256-<base64>`), `KeepAlive`, `Priority` (`RequestPriority`), and, on `FetchAsync`, `Method` (Fetch uppercases the six standard methods; other methods keep their case unless .NET's client would change them, such as `patch`). The optional `CancellationToken` is upstream's `signal`; cancelling it drops the connection and fails the call with `ACTION_FAILED` (`APIRequestError`, with a `Kind`). Cancel through a `CancellationSignal` and pass its `Token` to keep the reason on `InnerException`, which e2e failure text and reports omit (`APIRequestError.ToString()` can still show it). Keep the signal alive until the calls using it finish before disposing it.

`Request` is a test fixture: test bodies and `beforeEach`/`afterEach` get it, `beforeAll`/`afterAll` and worker fixtures do not. Full reference: docs/reference/request.mdx and docs/api-testing.mdx.

## Sign-in

There is no `test.setup` or saved `session` in a test body. Sign in inside each
test, or in the framework's per-test setup (NUnit `[SetUp]`, xUnit v3
`InitializeAsync`), with `Screen` actions or `Agent.ActAsync`; both fill a
`Secret`. To save a sign-in once and restore it, see `[E2ESetup]` and
`[E2ESession]` in the framework topics. `[E2ESessions("a", "b")]` on a test or class lists the
saved sessions it starts more contexts from, so their setup tests run first too.

A second user in the same test is `LaunchAsync(...)`: another
context of the test on a handle of its own, with its own cookies, `App`,
`Screen`, `Agent`, and engine members. On mobile it runs on another free
device of the target's pool, and fails with `UNSUPPORTED_CAPABILITY` when none
is free or the pool is leased; desktop has no second context.

```csharp
[Test]
[E2ESession("author")]
[E2ESessions("reviewer")]
public async Task A_reviewer_sees_the_comment()
{
    await using var reviewer = await LaunchAsync(new TestLaunchOptions { Name = "reviewer", Session = "reviewer" });
    await Screen.NavigateAsync("/documents/42");
    await reviewer.Screen.NavigateAsync("/documents/42");
    await Screen.GetByLabel("Comment").FillAsync("Ready for review");
    await Screen.GetByRole("button", "Post").TapAsync();
    await Expect.That(reviewer.Screen.GetByText("Ready for review")).ToBeVisibleAsync();
}
```

- `Session` names a saved session, and the test must list it with
  `[E2ESessions]` (or `[E2ESession]`), else `INVALID_CONFIG`. Without it the
  context starts signed out.
- `Name` labels the context's steps and video in the report: 1 to 64 letters,
  numbers, `_`, `-`, or `.`, unique in the test whatever the case, never
  `default` or `video`.
- `Target` names another configured target the context opens on (its engine,
  app, and permissions, on an engine worker of its own); left out, the test's
  own target. The context gets that target's services (an `app.service` target
  opens at its service's URL); a service it needs that the run did not start is
  `UNSUPPORTED_CAPABILITY` (add it to the test target's `needs`, or drop
  `autoStart: false`). `Session` cannot be restored there.
- It closes with the test, or earlier with `reviewer.CloseAsync()`. The test's
  own context throws on `CloseAsync()`.
- Await `LaunchAsync`: a test that returns first fails with `STEP_NOT_AWAITED`. An opening that rejects while the test still runs fails it with the opening's own error, even when nobody awaited it; awaiting it and catching that error is fine.

More: docs/reference/test-behavior.mdx, "Sign-in details".

Full reference: docs/features/signing-in.md, docs/reference/config.mdx ("Saved sessions"), docs/reference/security.mdx.

## Start near the screen under test

A test pays for every step before the screen it checks, on every run and on
every rerun while you fix it. Begin each test as close to its screen as the app
allows: sign in outside the flow (a saved session or a per-test setup), open
the screen by its path with `App.OpenAsync`, and seed data through an API.

More: docs/reference/test-behavior.mdx, "Start near the screen under test details".

## Popups and windows

`Screen` and `App` stay on the first screen for the whole test: the first
tab on the web, the first window on Electron and the desktop. They never follow
a popup or a new window, so a `Screen` query for something in one fails with
`LOCATOR_NOT_FOUND` and a hint that points at the test's context. Take the new
screen from `Context.Context` (cast it to `WindowContext` on an engine with
tabs or windows):

```csharp
var context = (WindowContext)Context.Context!;
await Screen.NavigateAsync("/cart");
var checkout = await context.WaitForScreenAsync(() => Screen.GetByRole("button", "Pay").TapAsync());
await checkout.GetByRole("button", "Confirm").TapAsync(); // every Screen query and action
await Expect.That(Screen.GetByRole("status")).ToHaveTextAsync("Paid"); // still the first tab
```

- `WaitForScreenAsync(() => trigger)` returns the tab or window the trigger
  opens; `ScreensAsync(new ScreenMatcher { Title = "..." })` lists the open ones,
  the first being `Screen`. `WaitForScreenAsync(new ScreenMatcher { Title = "..." })`
  waits for a screen the app opens on its own. `NewScreenAsync()` opens a blank
  one, and `NewScreenAsync("/path")` one at that path, where the engine can (`CanOpenScreens`).
- A screen adds `TitleAsync()`, `IsClosedAsync()`, `IsActiveAsync()`,
  `ActivateAsync()`, and `CloseAsync()` to everything `Screen` has.
- On the web, `screen.Members<WebScreenMembers>()` adds `UrlAsync()`,
  `WaitForURLAsync(url, timeout)`, `GotoAsync(url)`, `ReloadAsync()`,
  `ForwardAsync()`, `Mouse` (`MoveAsync`, `WheelAsync`, `DownAsync`, `UpAsync`),
  `EvaluateAsync<T>(expression, arg)`, `Locator(selector,
  new BrowserLocatorOptions { Within = ... })`, and `FrameLocator(selector)`,
  all on that screen's own tab whichever tab is active;
  `context.Members<PageMembers>()` has `UrlAsync()`, `GotoAsync(url)`, and
  `EvaluateAsync<T>(expression, arg)`, on the tab shown.
- `Screen.Keyboard.TypeAsync(text)` and `Screen.Keyboard.PressAsync(key)` send
  keys to whatever has focus on that screen, on every engine. On a web target
  the keyboard is a `WebKeyboard`:
  `((WebKeyboard)Screen.Keyboard).TypeAsync(text, new WebTypeOptions { Delay = ... })`
  types a character at a time on the test's budget (`screen.keyboard.type`).
  On Electron, `screen.Keyboard` is an `ElectronKeyboard`, whose `TypeAsync`
  takes `ElectronTypeOptions { Delay }`; a positive delay runs on the test's timeout.
  `DismissAsync()` hides the on-screen keyboard where the engine has one
  (`CanDismiss`).
- The agent acts on the active screen, which a popup does not become. Call
  `ActivateAsync()` on the popup before an `Agent.ActAsync` that works in it.
- A device target has one screen: a plain `Context`, and none of the screen
  members.

Full reference: docs/reference/context.mdx.

## The web context

`WebContext` is the test's context on a web target (`E2ETest.WebContext`). The
document engine has none. Prefer `App` and `Screen`; use `WebContext` for what
only a browser has: URL, cookies, viewport, offline (`SetNetworkAsync`), raw
keyboard and mouse. `WebContext.SetNetworkAsync(WebNetworkState.Offline)` cuts
the network of every tab and service worker for the rest of the test;
`WebNetworkState.Online` restores it. A request that reaches the network
fails, a navigation to a page no cache holds is `ACTION_FAILED`, and a page its
service worker cached still loads. Every test starts online.

More: docs/reference/test-behavior.mdx, "Web context details".

Full reference: docs/reference/web.mdx.

## Scope a test to targets

Name the config's targets a test runs on with `[Targets("chromium")]`, and the
platforms with `[Platforms("ios")]` (upstream's `targets` and `platforms` test
options), on a test method or a class. Other targets skip the test with the
cause `target-unavailable` (`platform-unavailable` for a platform). The closest
attribute wins: the method, then the class, then an enclosing or base class.
Use `[Targets]` when platforms cannot tell two targets apart, such as two
browsers or two builds of one app, instead of reading the viewport in a setup.
With both, the test runs on the targets that match both. It does not change
the fixture types.

Every run applies them, with or without a test filter. A skipped test starts no
session, and `report.json` lists it as skipped and not selected. The platform is
the one the test's engine reports.

With several targets, a class names its own by overriding `E2EFixture.TargetName`,
or reads it from a constructor argument the framework passes it (NUnit's
`[TestFixture(...)]` and `[TestFixtureSource]`, TUnit's `[Arguments]` and data
sources, or the type a generic class was closed with). The built instance's
`TargetName` decides where its tests run, so the framework builds and runs the
class once per target; a run fixture (`E2ERunFixture`) builds it with each set
of arguments to read the plan. Each attempt's result row and artifact directory
name its target, so one test on two targets keeps two rows and two artifact
directories; each target a test is left out on (a filter, `--last-failed`,
`[Fixme]`) keeps its own skipped row, with no attempts or artifacts, and only
that target's instance skips, except a pair whose test is a setup test, which
has no skipped row. A test that `--last-failed` passed on `web` and failed on
`other` runs on `other` alone. The same holds for a class whose target
the plan cannot read (below): each instance is judged on the target it runs on.

An xUnit class, collection, or assembly fixture is not built a second time, and
a TUnit data source's objects are not passed again: the constructor gets null
for them. The plan shows what such an instance answers, and test selection keeps
its tests on every target, so do not read the target from those objects. A class
that cannot be built this way is planned on the default target (`E2E_TARGET`,
else the first target), selected on every target, and still runs on its own. A
setup test and the tests that restore its session must run on the same target
(`COLLECTION_ERROR` otherwise).

When only a fixture object knows a class's target, name it with `[Targets]` on the
class. If the attribute leaves out the target the plan would use (a stand-in's
answer, else the default), the plan uses the first of the config's targets that it
names. The attribute also skips the test on every other target, so list each
target the object can give.

```csharp
[Targets("chromium")]
public async Task TwoUsers() { /* ... */ }
```

`COLLECTION_ERROR`: an empty list, a repeated name, a name the config does not
declare, or either attribute on a test or a class inside a `[Serial]` class (set
it on the serial class, or one around it).

## App and screen logs

`App.Logs` collects what the app wrote to its console during the attempt across
every tab or window, and `App.Errors` the uncaught errors, oldest first. On an
engine with screens (the web engine), each `WindowScreen` has its own
`Logs` and `Errors` for one tab or window. Both are a `LogStream<T>`:
`SnapshotAsync()` returns the entries so far, and `Watch()` returns a stream of
the entries arriving after the call. Entries are redacted and cut past 65,536
characters, and each attempt, retry, serial group member, and `LaunchAsync` context starts
with none. The web engine declares `EngineCapabilities.Logs` and `Errors`;
other engines fail the read with `UNSUPPORTED_CAPABILITY`. Full reference:
docs/reference/context.mdx.

## Habits

- Do not rely on the test timeout to stop a body. A timed-out body may keep
  running: its `App`, `WebContext`, and `Screen` calls are cancelled, including
  while teardown runs, and its other code still runs.

- Prefer `Agent.ActAsync` for user flows when a model is configured; one
  behavior and one goal per test, and end the test with a check of the
  outcome ("Structure").
- One test class per feature, one behavior per test, arrange, act, assert
  ("Structure"). Name a repeated locator or value once; act on the second
  item shown in a list mutation, never the first.
- Prefer role, label, and text names over `screen.Locator` or
  `GetByTestId`, which is the last resort.
- Prefer `Expect.That` with a locator when the check is exact. It needs no
  model and does not flake.
- Pass data in `Params`. Use `Values.Unique(...)` for fresh emails or names typed into fields,
  and a `Secret` for passwords.
- Never add a sleep: wait for the condition with a matcher, a locator
  `WaitForAsync()`, or `Agent.WaitForAsync(...)`.
- `await` every step, `Expect.Poll`, and `ToPassAsync`, else `STEP_NOT_AWAITED`. A step a
  read or a try started is cancelled when that read or try is given up on.
  What the body leaves running is cancelled when it ends, before teardown; a step is reported
  before an `Expect.Poll`. A poll that times out ends with `last: expected <got> to be <wanted>`.
- A task you start and never await fails the test with its own error when it faults while the test runs or right after it returns (the first failure wins); after that it is a run error `UNHANDLED_REJECTION` naming the last test that finished.
- Assert required literal fragments with a matcher such as
  `ToContainTextAsync`, and semantic outcomes where negation or phrasing can
  flip the meaning with `Agent.AssertAsync`.

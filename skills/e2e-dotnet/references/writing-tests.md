# Writing tests

## Contents

- Pick your framework
- Structure: one class, arrange-act-assert, one behavior
- Cases: what each requirement needs
- Review: before the suite is done
- Fixtures
- Locators
- Expect
- Sign-in
- Start near the screen under test
- The browser fixture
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
await App.OpenAsync("/todos");

// An exact interaction: an empty submit adds nothing.
await Screen.GetByRole("button", "Add").ClickAsync();
await Expect.That(Screen.GetByRole("listitem")).ToHaveCountAsync(0);

await Agent.ActAsync("add a todo with the given title", new ActOptions
{
    Params = new Dictionary<string, object?> { ["title"] = "Write the release notes" },
});

await Expect.That(Screen.GetByRole("listitem")).ToHaveCountAsync(1);
```

The agent drives the flow. A passing `Agent.AssertAsync` or locator
matcher checks the outcome and confirms the preceding actions for replay.
`Screen` actions are for low-level mechanics under test (like the empty
submit above) or configs with no model; a goal takes its values in
`Params`. Always read "Structure", "Cases", and "Review" next. Every test starts from a
fresh browser context with no page open, so it calls `App.OpenAsync` first.
There is no `describe`, `test.setup`, or tag of e2e's own: grouping, setup, and
categories are the framework's. For a serial group whose members share one
session (the page state of one member is still there in the next), mark an
NUnit fixture `[Serial]` and order its tests with `[DependsOnTest]`. The session
starts with the first member and ends with the group, and a member that fails
skips the rest. xUnit has no such attribute.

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
    setup fails there and confirms the setup `Agent.ActAsync` steps for the
    replay cache.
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
      matches, a typo included, and still confirms the earlier
      `ActAsync` steps).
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
    Android or iOS target, reset with `App.ClearStateAsync()` (topic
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
  variables to prompts in `Params` (`Values.Unique(...)` for a run-unique
  value, so the replay cache hits).
- **Prefer `Agent.ActAsync` when a model is configured.** When
  `e2e.config.json` configures a model, or code sets a model or a custom
  executor (`AgentOptions.Executor`, `E2EConfig.WithExecutor`; the JSON file
  cannot hold an executor), on the default agent (or on a named agent under `agents`, picked as topic `agent`
  explains), default to `Agent.ActAsync` for user flows (forms, buttons,
  list and CRUD mutations, navigation, sign-in, with the values in
  `Params`), and do not avoid it on a new user flow merely because an
  `[E2ESetup]` test or a sign-in helper uses `Screen` actions. Pair it with
  verifying checks at the end, so confirmed `ActAsync` steps record and
  replay without new model calls (a model-backed judgment such as
  `Agent.AssertAsync` still calls the model on a rerun). Reserve `Screen`
  actions for low-level mechanics that are themselves under test (the
  empty submit in the example above, a keyboard shortcut, a drag offset), a
  sign-in setup test, or a project with no model configured. Use `Expect`
  for exact values, counts, or field states; use `Agent.AssertAsync` alone
  when the screen shows the full semantic or visual outcome, and pair a
  deterministic `Expect` when exact phrasing or state must also hold
  (topic `debugging`, "Flaky tests"). A passing locator or engine matcher,
  `locator.WaitForAsync`, `Agent.AssertAsync`, or `Agent.WaitForAsync`
  confirms the `ActAsync` steps before it for the replay cache;
  `Expect.Poll` and a plain-value check confirm nothing.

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
        await App.OpenAsync("/todos");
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

For the replay cache (topic `agent`), a passing locator or engine matcher,
`locator.WaitForAsync`, `Agent.AssertAsync`, or `Agent.WaitForAsync`
confirms every `ActAsync` before it; `Expect.Poll` and a plain-value check
confirm nothing, so end with a locator check too. When the test fails,
every goal after the last passing confirmation runs live again on the next
run: the arrange block's closing wait keeps the setup goals cached while
you fix the act or the assertions.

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
- **A CSS selector, test id, or `Browser.EvaluateAsync` read** where a role,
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

- `App`: `OpenAsync(path)`, `BackAsync`, `RestartAsync`, `ClearStateAsync`,
  `ScreenshotAsync(label)`, `StartRecordingAsync`/`StopRecordingAsync`, and
  `BaseUrl` (the target URL with the run's port and no trailing slash, so
  `$"{App.BaseUrl}/api/users"` joins with one slash; null when the target
  declares no `app.url`). A path resolves against the target URL. `OpenAsync`
  and the agent's navigate step admit only `http:`, `https:`, and the exact
  `about:blank`; any other scheme is `POLICY_DENIED`. `RestartAsync` keeps
  cookies and storage, `ClearStateAsync` drops them, and both reopen the
  target URL inside their own step, so the report shows `app.restart` or
  `app.clearState` alone, with no `app.open` after it. `ClearStateAsync` is
  `UNSUPPORTED_CAPABILITY` with `Connect.ReconnectEndpoint` or an
  attempt-scoped `Browser` provider. `ScreenshotAsync(label)` returns the
  absolute path of a redacted screenshot artifact under `screenshots/`; it
  masks secure fields only, after a `Secret` fill too, so a secret the app
  shows anywhere else is in the image. `StartRecordingAsync(new RecordingOptions { Name = "dialog" })`
  records one span of the screen and `StopRecordingAsync()` returns its videos
  (`RecordedVideoFile.Path` or `RecordedVideoLink.Url`), one per page on the
  web when the page was replaced meanwhile. One recording at a time (a second
  start, or a stop with none running, is `INVALID_ARGUMENT`), and none while the
  test's `video` records (`UNSUPPORTED_CAPABILITY`: leave `video` off for the
  test). Like the test's video, it masks nothing.
- `Agent`: `ActAsync`, `AssertAsync`, `WaitForAsync`, `ExtractAsync<T>`
  (topic `agent`).
- `Screen`: the locators below.
- `Expect`: `Expect.That(locator, message?)`, `Expect.That(Browser)`, `Expect.Soft(locator)`, `Expect.Soft(screen)`, `Expect.Poll(read)`, `Expect.That(block).ToPassAsync()`.
- `Browser`: URL, title, cookies, viewport, raw keyboard and mouse, and
  responses (below).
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
  its items or rows. When the requirement names the whole collection, check
  every row in that container, duplicates included. If the order can change,
  sort copies before comparing the complete observed and expected lists.
- Text matches are **exact by default**. Pass `exact: false` for a
  case-insensitive substring, or a .NET `Regex`. On the web a `Regex` runs in
  the page as the JavaScript regular expression of the same pattern (its
  `IgnoreCase`, `Multiline`, and `Singleline` options travel as flags), over
  the raw text rather than whitespace-normalized text, so write a pattern both
  syntaxes read the same way: no `\z` or `\A`. A missed query makes a negated
  assertion pass, so check it positively.
- `GetByText` and `GetByLabel` return the innermost match, so a container
  echoing its child does not count twice. On a web page, `GetByText` matches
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
  its `<figcaption>`. A descendant with a role of its own adds only its label:
  a tab holding `Inbox <span role="status">3</span>` is `Inbox`. A node with no
  name reports `Name` null.
- `RoleOptions` adds `Checked`, `Disabled`, `Selected`, `Expanded`,
  `Pressed`, and `Level`.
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
- `Browser.Locator(css)` and `Browser.FrameLocator(css)` (see the browser
  fixture) reach a control a role, label, or text query cannot name, and an
  iframe. Use a selector only when those can't find the element. A plain
  query never enters an iframe.
- `Visible = true` (on `TextMatchOptions` or `RoleOptions`) drops nodes the
  page hides (a closed drawer) before the exactly-one rule, as
  `ToBeVisibleAsync` reads visibility: `display: none`, `visibility` other than
  `visible`, `content-visibility: hidden`, a closed `details` body, and
  everything inside a hidden `<iframe>`. An `aria-hidden` node that paints is
  visible, as upstream, but the tree leaves it out, so role queries and the
  agent never see it. On a device or a desktop app a role query skips every node
  the engine marks hidden, which can include one scrolled out of view (see
  Visibility in `mobile.md` and `macos.md`); `GetByText` and `GetByTestId` still
  match it. Unlike upstream, a box with no size reads as visible.
- On the web a `contenteditable` editing host, the root a TipTap, ProseMirror,
  Lexical, or Slate editor renders into, is a `textbox` for the agent. Its
  value is its text as rendered, so `ToHaveValueAsync`, `InputValueAsync`, and
  `FillAsync` work on it; an empty editor reads `""`. It is named by its
  `aria-label`, `aria-placeholder`, or the `data-placeholder` its editor
  paints. `GetByRole("textbox", name)` finds a host only with `role="textbox"`
  on it, as upstream's does; reach a bare host with `GetByLabel` or
  `GetByTestId`, since a name taken from `data-placeholder` goes once the
  editor has content.
- `GetByDisplayValue` never matches a checkbox or radio.

### Actions

`ClickAsync` (and `TapAsync`), `DoubleTapAsync` (and `DblClickAsync`),
`SecondaryTapAsync`, `LongPressAsync`, `HoverAsync`, `DragToAsync(target)`,
`SwipeAsync`, `FillAsync` (a string or a `Secret`), `PressSequentiallyAsync`,
`PressAsync`, `CheckAsync`, `UncheckAsync`, `ClearAsync`, `SelectOptionAsync`,
`FocusAsync`, `BlurAsync` (web only), `SetInputFilesAsync`, and
`ScrollIntoViewAsync`. Each waits up to the action timeout for exactly one
enabled, visible match. `UncheckAsync` on a checked native radio fails with
`ACTION_FAILED`.

- `PressAsync(key)` takes zero or more modifiers (`Shift`, `Control`, `Alt`,
  `Meta`, `ControlOrMeta`) and one key joined by `+`: `"Enter"`,
  `"Control+a"`, `"Shift+Tab"`. Any other key, such as `"Ctrl+a"`, `"ab"`, or
  `""`, fails with `INVALID_ARGUMENT` before the locator is resolved. On the
  web, a character that is not on a US keyboard (`"é"`) is pressed in Chromium
  only; Firefox and WebKit fail with `UNSUPPORTED_CAPABILITY`, so use
  `FillAsync` or `PressSequentiallyAsync` there.
- `FillAsync` sets the value with no key events. When the app reacts to
  keystrokes (autocomplete, a masked input), use `PressSequentiallyAsync(text)`;
  a `Secret` has no overload: pass it to `FillAsync`.
- `ClickAsync` and `DblClickAsync` run the same action as `TapAsync` and
  `DoubleTapAsync` but record their own step (`locator.click`,
  `locator.dblclick`).
- `Modifiers` on `ClickOptions` work on the web engine only; any other engine
  fails with `UNSUPPORTED_CAPABILITY`. `TapOptions.Count` above 2 needs an
  engine that declares `multiTap`. `TapOptions.Position` taps a point of the
  node's box, and `Screen.TapAtAsync` and `Screen.SwipeAsync` take viewport
  points (pixels, or `ScreenPoint` percentages). Prefer a locator: a point
  moves with the layout. The agent has no `long_press`, `right_click`,
  `hover`, `drag`, or `upload` tool yet. Each engine declares the action kinds
  it takes, and the screen refuses another with `UNSUPPORTED_CAPABILITY`
  before it resolves the node.
- `SetInputFilesAsync(path | paths | FilePayload)` sets the files of exactly
  one file input, or of a control that opens a file chooser (target the button
  or label over a hidden input, not the input). Paths resolve from the project
  root; a path that does not exist is `INVALID_ARGUMENT` before anything is
  clicked, and an empty list clears the input. A file input takes the files
  directly with no click; anything else is clicked with the chooser already
  awaited, and a control that opens no chooser fails with `ACTION_FAILED`
  (`opened no file chooser`). Only the web engine has it.

### Reads

`TextContentAsync`, `InputValueAsync`, `GetAttributeAsync`, `IsEnabledAsync`,
`IsDisabledAsync`, `IsCheckedAsync`, and `BoundingBoxAsync` wait for one match
until the action timeout, then read once with no retry for a value.
`IsVisibleAsync`, `IsHiddenAsync`, `CountAsync`, `AllAsync`, and
`AllTextContentsAsync` answer from the current screen at once. Use a matcher
when a value has to settle. `WaitForAsync` waits for a state (`attached`,
`detached`, `visible`, `hidden`).

- `TextContentAsync` is `null` for a node with no text and never falls back to
  the node's name. `InputValueAsync` returns `""` for a field with no value,
  never `null`; a node that holds no value at all (a heading) throws
  `ACTION_FAILED`, as does `IsCheckedAsync` on a node that cannot be checked,
  so query checkable controls by role. `InputValueAsync` on a checkbox or radio
  reads its value attribute, not its state.
- Text reads (`ToHaveTextAsync`, `ToContainTextAsync`, `TextContentAsync`,
  `AllTextContentsAsync`) read the node's rendered text, whitespace
  collapsed: on the web what `innerText` reads, not the label. An icon-only
  button reads `""`. Check a label with `ToHaveAccessibleNameAsync`.
- `ToHaveRoleAsync(role)` compares the role `Screen.TreeAsync()` shows, so a
  `switch` is not a `checkbox`.
- `Screen.TreeAsync()` returns the whole screen as the agent reads it (secrets
  redacted) and `Screen.DebugAsync()` prints it to the test's output. Use them
  to write a locator. A locator does not have them.
- `Screen.ScrollUntilVisibleAsync(locator, ...)` scrolls the viewport until
  the locator resolves visibly, else `LOCATOR_NOT_FOUND`; its `Timeout` is its
  own default of 30 seconds. `Screen.ScrollToAsync(ScrollEdge.Bottom)` scrolls
  the page or a list to an edge; `UNSUPPORTED_CAPABILITY` on the Windows
  engine. Both exist on a locator too, to scroll that node.

Full reference: docs/api/E2E/Locator.md, docs/api/E2E/Screen.md, docs/api/E2E/TextMatchOptions.md, docs/api/E2E/RoleOptions.md.

## Expect

`Expect.That(locator)` polls until the assertion timeout, then fails:
`ToBeVisibleAsync`, `ToBeHiddenAsync`, `ToBeInViewportAsync`, `ToBeAttachedAsync`,
`ToBeEnabledAsync`, `ToBeDisabledAsync`, `ToBeEditableAsync`, `ToBeCheckedAsync`,
`ToContainTextAsync`, `ToHaveTextAsync`, `ToHaveValueAsync`,
`ToHaveCountAsync`, `ToHaveAttributeAsync`, and more. `.Not` inverts a
matcher. A negated matcher passes on the first read that satisfies the
negation, and fails when none does before the timeout. `ToHaveTextAsync` compares the whole normalized text,
`ToContainTextAsync` a substring or `Regex`. List forms:
`ToHaveTextAsync(["Alpha", "Beta"])` needs exactly those matches in order;
`ToContainTextAsync(["Alpha", "Beta"])` needs each entry in a distinct match,
in order, extra matches allowed. On a device, a node whose centre the soft
keyboard covers is hidden for `ToBeVisibleAsync` and `ToBeHiddenAsync`, except the keyboard's
own keys, suggestion bar, and dock, the focused field, and a container with a
child still showing (topic `mobile`).

- `ToBeInViewportAsync(ratio)` waits for part of the one match, or that share
  of its box (0 to 1), to be inside the viewport, without scrolling. `.Not`
  accepts zero matches. On a device `ratio > 0` fails with
  `UNSUPPORTED_CAPABILITY` once the node is on screen, as does an engine
  without `ViewportIntersectionAsync`.
- `ToBeEditableAsync()` waits for an enabled control that is not read-only;
  `ToBeEditableAsync(false)` waits for a disabled or read-only one. A node with
  no read-only state, such as a button, fails the matcher, negated too. On a
  device only Android reports it.
- `Expect.That(Screen).ToHaveScreenshotAsync("home.png")` compares the whole
  screen, and `Expect.That(locator).ToHaveScreenshotAsync()` one element's box,
  against `<test file>-snapshots/<name>-<target>-<os>.png` (web only). The first
  run writes the file and fails: look at it, commit it, rerun. In CI nothing is
  written into the project; the file is attached under `.e2e/results/`.
  `E2E_UPDATE_SNAPSHOTS=1` writes missing and different files after an intended
  UI change. Files are per target and OS, so write CI's from a CI job with the
  update variable. The image masks secure fields only, so a secret the app shows
  anywhere else is in it; when the engine cannot prove every secure field was
  masked, the call fails with `POLICY_DENIED` and keeps no screenshot.
- `Expect.That(Browser).ToHaveURLAsync("/about")` (a string, or a `Regex`) and
  `ToHaveTitleAsync` poll the URL and the title. `ToHaveClassAsync(locator, "card active")`
  waits for the locator's `class` attribute: a string is the whole normalized
  class list, a `Regex` is tested against it.
- `Expect.That(locator, message)`, `Expect.That(screen, message)`, and their
  `Expect.Soft` forms open each assertion failure with the message.
- `Expect.Soft(locator)` and `Expect.Soft(screen)` record a failure and let the
  test go on; the test fails at its end with every failure listed.
- An `Expect.Poll` the test body did not await is cancelled when the body
  returns, and the test fails with `STEP_NOT_AWAITED` at the line of the call,
  whether or not it would have passed. `await` every matcher.
- `Expect.Poll(read)` retries any value: `ToBeAsync`, `ToSatisfyAsync`, and,
  in `E2E.NUnit`, `ToMatchAsync` with any NUnit constraint. A read that throws
  is one failing sample, not the end of the poll.
- `await Expect.That(block, message?).ToPassAsync(new PassOptions { Timeout, Intervals })`
  retries a block until it stops throwing, for several assertions that must
  pass in the same try. Use hard `Expect` calls with a short timeout inside it.
  With no `Timeout` the call needs a cancellation token that can end
  (`INVALID_CONFIG` otherwise). At the deadline it throws `ASSERTION_FAILED`
  with the last error as the inner exception.
- A `Timeout` of `TimeSpan.Zero` on a locator action, wait, matcher, or
  `Browser` wait sets no deadline of its own: the test timeout still bounds it.
  A negative `Timeout` is `INVALID_ARGUMENT` (`INVALID_CONFIG` from
  `Expect.Poll` and `ToPassAsync`). `Agent` calls take a positive `Timeout` only.
- For plain values, `Expect.That(value, "what it checks")` runs the value
  matchers at once, with no retry (`ToBe`, `ToEqual`, `ToMatchObject`,
  `ToContain`, `ToHaveLength`, `ToBeGreaterThan`, and more, each with `.Not`).
  The message opens every failure. `Expect.Any(typeof(int))`, `ObjectContaining`,
  and the other asymmetric matchers stand in for a value inside `ToEqual` and
  `ToMatchObject`. `Expect.Undefined` stands for `undefined` (`null` is only
  `null`). The framework's asserts (`Assert.That`) still work.
- There is no Standard Schema in .NET, so `ToMatchSchema` takes a
  `StandardSchemaV1<TOutput>` delegate returning
  `StandardSchemaV1Result<TOutput>.Success(output)` or `.Failure(issues)`;
  adapt your schema library in a lambda. It is synchronous.
  `Expect.Soft(screen, value).ToMatchSchema(schema)` returns `default` after a
  failure, where upstream returns `undefined`.

Every matcher and option: Full reference: docs/api/E2E/Expect.md, docs/api/E2E/LocatorExpect.md, docs/features/assertions.md.

## Sign-in

There is no `test.setup` or saved `session` in a test body. Sign in inside each
test, or in the framework's per-test setup (NUnit `[SetUp]`, xUnit v3
`InitializeAsync`), with `Screen` actions or `Agent.ActAsync`; both fill a
`Secret`. To save a sign-in once and restore it, see `[E2ESetup]` and
`[E2ESession]` in the framework topics.

```csharp
var admin = Credentials.User("admin");
await App.OpenAsync("/login");
await Screen.GetByLabel("Email").FillAsync(admin.Username);
await Screen.GetByLabel("Password").FillAsync(admin.Password);
await Screen.GetByRole("button", "Sign in").ClickAsync();
```

A password field's value never reaches the model, unless a page script hides
the field from e2e (see "Redaction" in the security reference). A text, value,
or attribute expectation on a secure field fails with `POLICY_DENIED`: assert
the outcome, not the value.

A secret from `Secrets.Get(name)` is a generic one: the agent fills it into
any editable field, a rich-text editor included. A `Credentials.User` password
is a password secret and needs a password field. A registered value passed as a
plain string is not a handle, so pass the `Secret`. Redaction replaces a secret
with `<secret:name>` in a failed matcher's quoted text (even when the page
echoed it upper-cased), in `Expect.That(Browser)` and `ToHaveScreenshotAsync`
failures, in `WaitForAsync` timeouts, and in the soft-failure aggregate. An
`Expect.Poll` failure redacts the secrets of every live session in the process.

Screenshots, the model's and the artifacts', mask secure fields only, after a
secret fill too. A generic secret in a plain input, or a value the app shows
anywhere else (a show-password toggle, a toast), is in the image and reaches
the model provider: use test credentials. `new WebBasicAuth(username, secret)`
in `WebEngineOptions.BasicAuth` redacts the password and the `Authorization`
credential as text only; a plain string password is not redacted.

Full reference: docs/features/signing-in.md, docs/reference/security.mdx.

## Start near the screen under test

A test pays for every step before the screen it checks, on every run and on
every rerun while you fix it. Begin each test as close to its screen as the app
allows:

- Sign in outside the flow. Save the sign-in once as a session (`[E2ESetup]`
  and `[E2ESession]`, topics `writing-tests-nunit` and `writing-tests-xunit`).
  Otherwise, or to seed data, do it in the framework's per-test setup (NUnit
  `[SetUp]`, which runs after the base class's own, so `Browser` is ready;
  xUnit v3 `InitializeAsync`, which calls `await base.InitializeAsync()` first):
  request the app's sign-in API with an `HttpClient`, then pass its cookies to
  `Browser.SetCookiesAsync`. To call the API as a user the test signed in
  through the UI, send `Browser.CookiesAsync(url)` in the `Cookie` header: it
  returns only the cookies the browser would send to that URL. Click through
  the form only in the test that covers it ("Sign-in").
- Open the screen by its path, `App.OpenAsync("/projects/42/settings")`, not
  the home page and three taps. `navigate` over MCP takes the same path.
- Create the data the screen needs through the app's API in that setup, under a
  run-unique name (`Guid.NewGuid()`). Check the response in the setup: a failed
  seed then fails there, not at the action timeout on a locator. Delete the
  data in the teardown (NUnit `[TearDown]`, xUnit v3 `DisposeAsync`, which
  cleans up before it calls the base), which runs after a failure too. A
  `Secret` from `Credentials.User` cannot go into a request body: read the
  account for the API from your own variables.

```csharp
private sealed record Project(string Id); // the shape of the API response

private HttpClient? _api;
private string _projectId = "";

[SetUp]
public async Task CreateProject()
{
    // A Secret cannot go into a request body, so a setup that calls the API
    // reads its own test account, such as these variables.
    var email = Environment.GetEnvironmentVariable("APP_ADMIN_EMAIL");
    var password = Environment.GetEnvironmentVariable("APP_ADMIN_PASSWORD");
    var jar = new CookieContainer();
    _api = new HttpClient(new HttpClientHandler { CookieContainer = jar }) { BaseAddress = new Uri(App.BaseUrl!) };
    (await _api.PostAsJsonAsync("/api/sign-in", new { email, password })).EnsureSuccessStatusCode();
    await Browser.SetCookiesAsync(jar.GetAllCookies().Select(c => new BrowserCookie { Name = c.Name, Value = c.Value, Url = App.BaseUrl }).ToList());
    var created = await _api.PostAsJsonAsync("/api/projects", new { name = $"Project {Guid.NewGuid()}" });
    created.EnsureSuccessStatusCode(); // a failed seed fails here
    _projectId = (await created.Content.ReadFromJsonAsync<Project>())!.Id;
}

[TearDown]
public async Task DeleteProject()
{
    // Runs after a failure too, and after a SetUp that failed partway.
    if (_api is not null && _projectId.Length > 0)
    {
        var deleted = await _api.DeleteAsync($"/api/projects/{_projectId}");
        if (!deleted.IsSuccessStatusCode && deleted.StatusCode != System.Net.HttpStatusCode.NotFound)
        {
            deleted.EnsureSuccessStatusCode();
        }
    }

    _api?.Dispose();
}

[Test]
public async Task Renames_a_project()
{
    await App.OpenAsync($"/projects/{_projectId}/settings"); // straight to the screen under test

    await Agent.ActAsync("rename the project to {name} and save", new ActOptions
    {
        Params = new Dictionary<string, object?> { ["name"] = "Atlas" },
    });
    await Screen.GetByRole("status").Filter(hasText: new Regex(@"^Saved$")).WaitForAsync();
    await App.OpenAsync($"/projects/{_projectId}/settings"); // reopened: the promise is that it is saved

    await Expect.That(Screen.GetByLabel("Name")).ToHaveValueAsync("Atlas");
}
```

On a device there are no cookies and `App.OpenAsync()` takes no path, unless the
target declares `app.linkBase` (`"linkBase": "myapp://"` makes
`App.OpenAsync("/projects/42")` open `myapp://projects/42`):
`Device.OpenLinkAsync("myapp://projects/42")` opens a route, or a sign-in
link, in the app.

Grow a test that spans several screens one screen at a time when you have
not checked its steps live: write up to the next screen you have not seen
pass, end it with a temporary check of that screen, run it, then replace
the check with the next part. The finished test keeps only its outcome
checks, in the assert block. An `ActAsync` that a later check confirmed
replays from the cache with no model call, and the cache keeps those entries
when a later line fails, so each run pays model calls only for its new part.
That holds for a first attempt with a read-write cache: a retry never replays,
and in CI the cache is read-only by default, so grow the test outside CI and
without an NUnit `[Retry]` (cache modes: topic `running`). Keep the title and
the goals already written as they are while the test grows: a cache entry
belongs to the test's file and title path and the goal's instruction and
params. A setup's run-unique value in a goal's `Params` goes in as
`Values.Unique(...)` (topic `agent`), or every run misses.

## The browser fixture

`Browser` works with `WebEngine` only; the document engine answers
`UNSUPPORTED_CAPABILITY`. Prefer `App` and `Screen`; use `Browser` for what only
a browser has.

- **Navigation:** `GotoAsync(url, new GotoOptions { WaitUntil, Timeout })`,
  `ReloadAsync`, `BackAsync`, `ForwardAsync`, `UrlAsync`, `TitleAsync`,
  `WaitForURLAsync`, `SetViewportAsync`. `EvaluateAsync<T>` returns plain JSON
  only: a class instance (a `DOMRect`, an element) is `INVALID_ARGUMENT`, so
  return `rect.toJSON()` or the fields you need. It fails with `EVALUATE_FAILED`
  when the code threw.
- **`Locator("css or xpath")`:** a locator from a raw selector, for a control no
  role, label, or test-id query names. Not portable: a last resort.
  `Keyboard.*` and `Mouse.*` are unfocused input: prefer `PressAsync` and
  `FillAsync` on a locator.
- **`FrameLocator("#payment")`:** a `Screen` scoped to one iframe
  (`Browser.FrameLocator("#payment").GetByLabel("Card number")`); only a frame
  locator reaches its content. The agent's tree shows a frame from another site
  (a hosted card field) as an `iframe` node with none of its content, so script
  steps there with `Browser.FrameLocator` and judge its content with `Vision`;
  an `Agent.ActAsync` whose only change is in that frame records no replay.
  `Expect.That(frame).ToHaveScreenshotAsync` and `TreeAsync` refuse a frame with
  `INVALID_ARGUMENT`: call them on `Screen`, or on a locator inside it.
- **Shadow DOM and inert content:** `Screen` queries reach open shadow roots
  and closed roots attached with `attachShadow`, not declarative closed roots.
  The agent doesn't see content that takes no input (an `inert` subtree,
  everything outside a modal `<dialog>` opened with `showModal()`), so it never
  aims at it; locators still find it.
- **Network:** `WaitForResponseAsync(pattern | predicate, timeout?)` returns a
  `PageResponse` (`Url`, `Status`, `Headers`, `BodyAsync()`, `TextAsync()`,
  `JsonAsync<T>()`); `WaitForRequestAsync` resolves when the page sends the
  request. Start either wait before the triggering action, and await it after.
  Nothing matching in time is `ACTION_FAILED`, and a relative pattern with no
  base URL is `APP_URL_REQUIRED`.
  `RouteAsync(pattern, handler)` and `UnrouteAsync(pattern)` intercept requests,
  newest route first. The handler calls exactly one of `FulfillAsync`,
  `ContinueAsync`, `FallbackAsync`, or `AbortAsync` (none or two fails the next
  step with `ACTION_FAILED`). `UnrouteAllAsync()` removes every route. A pattern
  is a glob string (`*` within one path segment, `**` across `/`) or a `Regex`
  matched against the full URL, or a `RouteMatcher { Method, Url | UrlRegex }`
  for one HTTP method.
- **State:** `CookiesAsync(urls?)`, `SetCookiesAsync([...])` (refuses a
  non-http(s) URL with `POLICY_DENIED`), `ClearCookiesAsync(new CookieFilter { ... })`
  (a `Regex` runs as JavaScript, so write `$` not `\z`; no options removes every
  cookie, local and session storage stay), and
  `EmulateMediaAsync(new WebMedia { ColorScheme, ReducedMotion })` (call it
  before `App.OpenAsync`; for every test, set it on the engine).
- **Time and tabs:** `Clock` (Playwright's `Page.Clock`): install and pause
  before `App.OpenAsync`, then `RunForAsync` to fire the page's timers; only
  the page's time moves, the test's timeouts and `Expect` polling keep real
  time. A tab the app opens (`target="_blank"`) opens in the background:
  `WaitForPopupAsync(() => trigger)` makes it active and returns it, and
  `Tabs()` and `NewTabAsync()` list and open others.
- **`Name` and `Version`:** `BrowserName.Chromium`, `Firefox`, or `Webkit`
  (always `Chromium` over CDP). Skip on a browser in the body with
  `Assert.Ignore(reason)`.
- **Init scripts:** `AddInitScriptAsync(source | WebInitScript)` runs before the
  page's own scripts, in every tab and frame; call it before `App.OpenAsync`.
  For every test, set `InitScripts` on the engine.

```csharp
await Browser.AddInitScriptAsync(WebInitScript.FromFunction("(value) => { Math.random = () => value; }"), 0.5);
await App.OpenAsync("/raffle");
```

A function cannot close over test variables; pass a JSON `arg` instead. A
script added after the page opened runs from the next navigation or reload.

### Handle a dialog

An unhandled `alert`, `confirm`, `prompt`, or `beforeunload` dialog fails the
next step, and is dismissed. Register a handler first. It covers every tab for
the rest of the test, and the newest one answers. The call returns a function
that removes it:

```csharp
var off = await Browser.OnDialogAsync(DialogHandler.Accept);
await Screen.GetByRole("button", "Delete").TapAsync();
await off();
```

A function handler gets the `Dialog` (`Type`, `Message`) and must call
`AcceptAsync(text?)` or `DismissAsync()` before it returns; one that does not,
or that throws, fails the next step (`INVALID_STATE`).

### Download a file

```csharp
var file = await Browser.WaitForDownloadAsync(() =>
    Screen.GetByRole("link", "Export CSV").TapAsync());
var csv = await File.ReadAllTextAsync(file.AbsolutePath);
```

The file is a `download` artifact of the step. Read it through `AbsolutePath`,
which works with a hosted browser whose provider serves `Downloads` too; `Path`
is relative to the attempt's artifact directory, not to the project. A trigger
that returns and starts no download within the timeout fails with
`ACTION_FAILED`. Without `Downloads` on the provider, a download on a browser on
another machine fails with `ENGINE_FAILURE`. A text download (`text/*` or
`application/json`) is rewritten in place when the session holds a secret value
(every form of it becomes `<secret:name>`); a binary file, a file that is not
UTF-8 or contains NUL bytes, or a session with no secret leaves it as served and
`incomplete`. A scan with an app secret (its own, or one from a session beside it) labels the download `complete`; with provider keys alone (a key that reaches the app through `inheritEnv`) it rewrites a key whole, scans files up to 16 MiB only, and keeps `incomplete`. `WaitForDownloadsAsync(trigger, count, timeout?)` calls the
trigger once and returns `count` files in start order, each its own artifact; a
`count` below one is `INVALID_ARGUMENT`.

Full reference: docs/api/E2E/Browser.md, docs/reference/web.mdx.

## Habits

- Prefer `Agent.ActAsync` for user flows when a model is configured; one
  behavior and one goal per test, and end the test with a check of the
  outcome ("Structure").
- One test class per feature, one behavior per test, arrange, act, assert
  ("Structure"). Name a repeated locator or value once; act on the second
  item shown in a list mutation, never the first.
- Prefer role, label, and text names over `Browser.Locator` or
  `GetByTestId`, which is the last resort.
- Prefer `Expect.That` with a locator when the check is exact. It needs no
  model and does not flake.
- Pass data in `Params`. Use `Values.Unique(...)` for fresh emails or names,
  and a `Secret` for passwords.
- Never add a sleep: wait for the condition with a matcher, a locator
  `WaitForAsync()`, or `Agent.WaitForAsync(...)`.
- `await` every step, `Expect.Poll`, and `ToPassAsync`, else `STEP_NOT_AWAITED`.
- Assert required literal fragments with a matcher such as
  `ToContainTextAsync`, and semantic outcomes where negation or phrasing can
  flip the meaning with `Agent.AssertAsync`.

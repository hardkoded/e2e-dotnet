---
title: Soft assertions and evidence
description: "Keep a failed e2e check and continue the test with soft assertions, and save a redacted screenshot of the screen as a test artifact."
sidebar:
  label: "Soft assertions & evidence"
---

## Soft checks

- `Expect.That(locator, message)`, `Expect.That(screen, message)`, and their `Expect.Soft` forms take an optional message. It opens each assertion failure of the matchers, `Not` included, before the matcher and the locator, and the `LOCATOR_AMBIGUOUS` error of a locator that matches more than one node (also from `ToHaveScreenshotAsync`). An invalid option or a denied read fails without it. `Expect.That(WebContext)` takes none; its failure names the matcher.

  ```csharp
  await Expect.That(Screen.GetByTestId("cart-empty"), "the cart is empty").ToBeVisibleAsync();
  // ASSERTION_FAILED: the cart is empty: expect.toBeVisible failed
  // locator: getByTestId("cart-empty")
  ```

- `Expect.Soft(locator)` and `Expect.Soft(screen)` record each failure and let the test go on. On NUnit the failures land on the test result, as inside `Assert.EnterMultipleScope`, and the test fails when it ends with every failure listed, also when it calls `Assert.Pass`, `Assert.Ignore`, or `Assert.Inconclusive` after one. On xUnit v3 they stay on the session, and the test fails when it is disposed, with every failure in one message.
- A soft locator matcher keeps the `LOCATOR_AMBIGUOUS` error of a locator that matches more than one node as a failure too. Other errors, such as an invalid option or a denied read, still throw.
- `Expect.Soft(screen)` keeps the failures of `ToHaveURLAsync` and `ToHaveTitleAsync` the same way, and `Expect.Soft(locator)` keeps `ToHaveClassAsync`. `Expect.Soft(WebContext)` keeps the older browser forms of all three.
- `Expect.Soft(screen, value, message)` keeps the failure of a value check the same way (see [Value checks](#value-checks)).
- A soft failure from code a test body left running after it ended is dropped: that test already has its verdict, and the test running then is not charged with it.
- `Expect.Poll(read)` retries a value. It takes every value matcher of `Expect.That(value)` with an `Async` suffix (`ToEqualAsync`, `ToMatchObjectAsync`, `ToContainAsync`, `ToHaveLengthAsync`, `ToHavePropertyAsync`, `ToMatchAsync(string or Regex)`, `ToBeGreaterThanAsync`, `ToBeCloseToAsync`, `ToBeOKAsync`, `ToMatchSchemaAsync`, and the rest), plus `ToSatisfyAsync(predicate)`. They work on every test framework. A `Resolves` or `Rejects` matcher, or a `ToPassAsync` block, called inside a read ends with that read, so a read the poll gave up on leaves nothing running in the test. `E2E.NUnit` also adds `ToMatchAsync` with any NUnit constraint: `await Expect.Poll(() => ReadCountAsync()).ToMatchAsync(Is.GreaterThan(3));`. A read that throws, or a matcher that refuses the value's type, is one failing sample, not the end of the poll. Without a `Timeout`, a poll inside a test waits for the config's `assertionTimeout`; without `Intervals`, it uses the config's `expect.poll.intervals` in a test or suite hook, and `toPass` takes the config's `toPass` defaults the same way. A poll ends with the deadline of the session or test it runs in, however long its own `Timeout`: it fails with the session's timeout, and the poll's last failed assertion (`stopped at the attempt deadline after N ms`) is reported beside it as a secondary error. It also stops when the session closes or the token the session or host was opened with is cancelled. A `Timeout` of `TimeSpan.Zero` sets no deadline of its own: the poll runs until the session's deadline or the cancellation token you pass ends. `PollOptions.Intervals` lists the pauses between reads: the config's `expect.poll.intervals` in a test or suite hook, else 100, 250, 500, then 1000 ms by default, and the last pause repeats. Set the default pauses for every call with `"expect": { "poll": { "intervals": [100] } }`; a call's own `Intervals` wins. `PollOptions.Interval` is deprecated: pass `Intervals` with one pause. It warns once on stderr, and passing both is `INVALID_CONFIG`. A poll the test body did not await is cancelled when the body returns, and the test fails with `STEP_NOT_AWAITED` at the line of the call, whether or not the poll would have passed (`await` every `Expect.Poll` matcher). A body that threw keeps its own error. A step a read or a `ToPassAsync` try started (a locator assertion, a tap) is cancelled when that read or try is given up on.


## Retrying a block

`Expect.That(block).ToPassAsync(options)` retries a block until it stops throwing. Use it when several assertions must pass in the same try. For a single changing value, use `Expect.Poll(read)`. The block is an `Action`, a `Func<Task>`, or a `Func<CancellationToken, Task>`. The optional message opens the timeout error.

```csharp
await Expect
    .That(
        async () =>
        {
            var response = await http.GetAsync("/api/orders/42");
            Expect.That((int)response.StatusCode).ToBe(200);
            await Expect.That(Screen.GetByRole("status")).ToHaveTextAsync("Ready", timeout: TimeSpan.FromMilliseconds(200));
        },
        "the order is ready"
    )
    .ToPassAsync(new PassOptions { Timeout = TimeSpan.FromSeconds(5) });
```

| Option | Type | Default |
| --- | --- | --- |
| `Timeout` | `TimeSpan?` | In a test or a suite hook: `toPass.timeout` of the config. Elsewhere `TimeSpan.Zero`, which is `INVALID_CONFIG` with no token that can end. In the `toPass` config key itself, `TimeSpan.Zero`. |
| `Intervals` | `IReadOnlyList<TimeSpan>?` | In a test or a suite hook: `toPass.intervals` of the config. Elsewhere 100, 250, 500, then 1000 ms, as in the `toPass` config key itself. |

- `Timeout` is the deadline, from zero through `2147483647` ms. At zero there is no timeout of its own: the block is retried until the cancellation token you pass ends, so outside a test a positive `Timeout` (or a token that can end) is required, or the call fails with `INVALID_CONFIG`.
- `Intervals` are the pauses between tries, each a positive whole number of milliseconds. The last pause repeats.
- A try fails when the block throws. The next try comes after the next pause. A `SkipException` ends the retry and propagates.
- `Not.ToPassAsync()` passes on the first try that throws, and fails at the deadline when every try passed (`last: the block passed`).
- `Expect.Soft(screen, block).ToPassAsync()` keeps a timeout as a soft failure, and the test goes on.
- Inside the block, give a locator matcher a short `timeout`, so more tries fit before the deadline. Use `Expect`, not `Expect.Soft`, since a soft failure never fails a try.
- Each try gets a token that ends when the try fails or is cut at the deadline, so pass it on to steps and nested polls.
- Await every `ToPassAsync` call.

At the deadline it throws `ASSERTION_FAILED` that names the call, then the message when given, then the last error, which is also the inner exception:

```text
expect(...).toPass() timed out after 5000 ms
the order is ready
last: expected 202 to be 200
```

The last line is `last: no try completed` when no try finished. A value that is not a block is `INVALID_ARGUMENT`. A negative or too long `Timeout`, an empty or invalid `Intervals`, or no positive timeout outside a test is `INVALID_CONFIG`, before the first try.

Set defaults for every call with the `toPass` config key: `"toPass": { "timeout": 10000, "intervals": [100, 250, 500] }`. A call's own options win. Not ported: the phase deadline of a test or hook, the last error recorded under `secondaryErrors`, and the hook-deadline defaults of `toPass` in `beforeAll` and `afterAll`. The port has no runner phases, so the caller's cancellation token bounds a block with no timeout.

## Value checks

`Expect.That(value, message)` checks a plain value at once, without retrying. For a value that may still change, use `Expect.Poll(read)`. The optional message opens every failure, and survives `Not`:

```csharp
var links = await Screen.GetByRole("link").CountAsync();
Expect.That(links, "the playground lists its pages").ToBeGreaterThanOrEqual(2);
Expect.That((double)links / links, "a ratio of a number to itself").ToBeCloseTo(1);
Expect.That(order).ToMatchObject(new { customer = new { Name = "Ada" }, Lines = new[] { new { Sku = "a" }, new { Sku = "b" } } });
Expect.That(payload).ToEqual(new { Id = Expect.StringMatching("^usr_"), CreatedAt = Expect.Any(typeof(DateTime)) });
```

| Matcher | Description |
| --- | --- |
| `ToBe` | Compares as JavaScript's `Object.is` does: `NaN` equals `NaN`, `0` is not `-0`, an object must be the same instance |
| `ToEqual` | Recursive structural equality, whatever the class: a record equals an object with its property names; each dictionary (`Map`) entry or set (`Set`) item matches a distinct entry of the other collection, in any order; a dictionary (`Map`) or set (`Set`) subclass can equal its base type when their entries match |
| `ToStrictEqual` | `ToEqual` that also compares classes (an anonymous type and a dictionary are the plain object) and tells a member that holds `Expect.Undefined` from a missing one |
| `ToMatchObject` | Recursive subset match; an array matches element-wise with equal length; a `Regex` in the expected value matches only a `Regex` with the same pattern and options, so use `Expect.StringMatching(new Regex("^paid$"))` to test a string; a `Uri` in the expected value matches another `Uri` with the same address |
| `ToBeTruthy`, `ToBeFalsy` | Truthy or falsy value |
| `ToBeNull`, `ToBeUndefined`, `ToBeDefined` | `null`, `Expect.Undefined`, or anything but `Expect.Undefined` (`null` is defined) |
| `ToHaveLength` | `Length` or `Count` equals the expected number; a negative expected is `INVALID_ARGUMENT`, negated too |
| `ToHaveProperty` | Property at a dotted path or a list of keys, optionally equal to a value |
| `ToContain` | String or collection containment |
| `ToContainEqual` | Collection holds an item equal by `ToEqual` rules; a string fails as `ASSERTION_FAILED` |
| `ToBeInstanceOf` | Instance of a type, `ToBeInstanceOf<TClass>()` or `ToBeInstanceOf(typeof(TClass))` |
| `ToThrow` | Calls the function (an `Action` or a `Func<T>`) once and requires it to throw |
| `ToMatch` | String substring or `Regex` match |
| `ToBeGreaterThan`, `ToBeGreaterThanOrEqual`, `ToBeLessThan`, `ToBeLessThanOrEqual` | Numeric bound holds |
| `ToBeCloseTo` | Within `10 ** -digits / 2` of the expected number; `digits` defaults to 2 |
| `ToBeOK` | A `Response` (from `request`) or a `WebResponse` (from `WaitForResponseAsync` or a route's `FetchAsync`) whose status is 2xx. The failure names the status and the URL's origin and path, never its credentials, query, or fragment, and the body is never read. Any other value fails with `toBeOK requires a response`, negated too |

`ToEqual` and the matchers that use its rules compare byte buffers by content: a `Memory<byte>` or `ReadOnlyMemory<byte>` (upstream's `ArrayBuffer`) and an `ArraySegment<byte>` (its `DataView`). A buffer is equal only to a buffer, and a segment only to a segment; neither equals a `byte[]`. `ToStrictEqual` also tells a `Memory<byte>` from a `ReadOnlyMemory<byte>`, and your own subclass of a dictionary or a set from its base class.

`ToThrow` takes nothing (any throw), a `string` (its message contains the text), a `Regex` (its message matches), a type (`ToThrow<TException>()`, an `is` check), an `Exception` (the same message and the same `InnerException` chain, whatever the class), or an asymmetric matcher (asked about the thrown value). A value that is not a function fails as `ASSERTION_FAILED`. An async function does not throw, it returns a `Task`: `ToThrow` fails on it with a hint to use `Rejects`, and `Not.ToThrow()` passes on it.

`Expect.That(task).Resolves` and `.Rejects` run every value matcher on what a `Task` settles with, each as a method with the `Async` suffix that returns a `Task` to await: `await Expect.That(LoadOrderAsync(7)).Resolves.ToMatchObjectAsync(new { Status = "paid" });` and `await Expect.That(LoadOrderAsync(-1)).Rejects.ToThrowAsync("no such order");`. `Not` inverts the matcher only, before or after `Resolves` and `Rejects`: a task that settles the other way always fails. After `Rejects`, `ToThrow` checks the exception as it is, without a call. After `Resolves`, an `Exception` result counts as thrown, a function is called, and any other value is nothing thrown. A non-generic `Task` resolves with `Expect.Undefined`. A value that is not a `Task` is `INVALID_ARGUMENT`. Inside a test the call is tracked like a poll: a phase that returns before it finished fails with `STEP_NOT_AWAITED`, at the line of the call. `Expect.Soft(screen, value).Resolves` and `.Rejects` keep a failure and complete. A skip of the running test (the test framework's own skip exception) thrown by the function, or a task that rejects with it, skips the test instead of counting as a thrown value, with `Not` too. Not ported: `.resolves` of a thenable (.NET has only `Task`).

A matcher that cannot evaluate its value fails as `ASSERTION_FAILED`, like a mismatch, as `ToContain` on a number does. `Not` inverts a matcher. A negative expected of `ToHaveLength` or of locator `ToHaveCountAsync` is `INVALID_ARGUMENT`, negated too, and under `Expect.Poll` it ends the poll on the first read instead of retrying to the timeout; the ordering matchers and `ToBeCloseTo` take a `double` bound, so a non-number bound cannot be passed.

`Expect.CloseTo(number, digits)` stands in for a number within `10 ** -digits / 2` of `number` (the rule of `ToBeCloseTo`; `digits` defaults to 2, a negative one is `INVALID_ARGUMENT`) and reads as `CloseTo 59.99 (2 digits)` in a failure. `Expect.Any(type)`, `Expect.Anything()`, `Expect.ObjectContaining(sample)`, `Expect.ArrayContaining(sample)`, `Expect.StringContaining(sample)`, and `Expect.StringMatching(sample)` stand in for a value inside `ToEqual`, `ToStrictEqual`, `ToMatchObject`, `ToContain`, `ToContainEqual`, `ToThrow`, and `ToHaveProperty`. A `StringMatching` matcher can be reused across fields and `Expect.Poll` reads: every comparison searches from the beginning, so a negated poll keeps matching the same text until it changes. `Expect.Soft(screen, value, message)` keeps a failure for the end of the test instead of throwing it.

`ToMatchSchema` takes a `StandardSchemaV1<TOutput>` delegate, since there is no Standard Schema in .NET: it returns the schema's output (defaults applied) when the value matches, lists every issue by its path when it does not, and negated returns `null`. A schema that validates asynchronously cannot be passed. `Expect.Soft(screen, value).ToMatchSchema(schema)` keeps a failure for the end of the test and returns `default` (`null` for a reference output, `0` for an int) instead of `undefined`. `Expect.Undefined` is `undefined`, which C# has no value for: `null` is only `null`. `ToEqual` ignores a member that holds `Expect.Undefined`, and `Expect.Anything()` matches neither `null` nor `Expect.Undefined`.

## Evidence screenshots

`Screen.ScreenshotAsync(label)` saves a redacted screenshot under the attempt's `screenshots/` directory and returns the absolute path of the file it wrote (`<number>-<label>.png`); the report records the path relative to the artifact root. It captures the viewport, or with `new AppScreenshotOptions { FullPage = true, Clip = new ScreenshotClip(x, y, width, height) }` the whole page, a part of the viewport, or a part of the page (see [Whole page and clip](#whole-page-and-clip)). It masks secure fields only, after a `Secret` fill too, so a secret the app shows anywhere else is in the image. The screenshots a model sees (`Vision = On`, `Only`, the agent's own looks, `e2e mcp`, and `e2e explore` findings) work the same way: a generic secret filled into a plain input, or a value the app shows outside a secure field, reaches your model provider, so use test credentials. It fails with `UNSUPPORTED_CAPABILITY` on an engine that keeps no screenshot artifact, on `FullPage` with an engine that does not declare `FullPageScreenshots`, and on a `Clip` of the viewport with an engine that reports no viewport, and with `POLICY_DENIED` on iOS and Android when a secure field on screen has no bounds to mask. The web, mobile, and Windows engines keep screenshot artifacts. A secret spelled into the label is redacted before it names the file.


### Whole page and clip

```csharp
var page = await Screen.ScreenshotAsync("receipt", new AppScreenshotOptions { FullPage = true });
var header = await Screen.ScreenshotAsync(new AppScreenshotOptions { Clip = new ScreenshotClip(0, 0, 1280, 80) });
```

| Option | Type | Default |
| --- | --- | --- |
| `FullPage` | `bool?` | `false` |
| `Clip` | `ScreenshotClip(X, Y, Width, Height)` | none |

- `FullPage` captures the whole scrollable page. The web and Electron engines capture it; the mobile, Windows, and macOS desktop engines refuse with `UNSUPPORTED_CAPABILITY`, which the engine itself throws. Every secure field on the page is masked, not only those in the viewport.
- `Clip` keeps one rectangle in the viewport's logical unit (CSS pixels on the web, points on iOS and macOS, dp on Android unless [`Coordinates = MobileCoordinates.Px`](/get-started/mobile/#coordinates) is set), measured from the viewport's top-left corner, or from the page's with `FullPage`. The part outside the screenshot is left out. A clip of the viewport needs no flag: the harness cuts it from the engine's screenshot at the screenshot's own density, on any engine that reports its viewport and writes PNG screenshots.
- A `Clip` that is not finite or has a width or height of 0 or less, one with nothing inside the viewport (or the page, with `FullPage`), and one that covers less than one pixel of the screenshot are `INVALID_ARGUMENT`.
- The step is labeled with the label, then `full page` and the clip when it has them.

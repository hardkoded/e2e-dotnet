// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Internal;
using BrowserName = E2E.Bidi.Install.BrowserName;
using Cookie = E2E.Engine.BrowserCookie;

namespace E2E.Bidi;

/// <summary>
/// The browser members on <c>context</c>: what a test asks of the browser rather than of a control on the page. Each call is a
/// <c>context.&lt;method&gt;</c> step bounded by the action timeout, or by the test's for a navigation. Upstream's <c>createBrowser</c> in
/// <c>browser.ts</c> and its <c>BidiBrowserMembers</c> (<c>fixtures.ts</c>); the port's members are a class, and each method reads the
/// cancellation token of its own call. The deprecated <c>browser</c> fixture, its tabs, and <c>newTab</c> and <c>waitForPopup</c> are not
/// ported (COMPATIBILITY.md, "Not ported"): <c>context.screens()</c>, <c>newScreen()</c> and <c>waitForScreen()</c> replace them.
/// </summary>
internal sealed class BidiBrowser
{
    private readonly BidiSurface _surface;
    private readonly BidiSteps _steps;
    private readonly Func<string, string> _resolveUrl;
    private readonly PageMembers _page;

    internal BidiBrowser(BidiSurface surface, BidiSteps steps, Func<string, string> resolveUrl)
    {
        _surface = surface;
        _steps = steps;
        _resolveUrl = resolveUrl;
        _page = new PageMembers(surface, steps, resolveUrl, "context");
        Keyboard = new BidiKeyboard(this);
        Mouse = new BidiMouse(this);
        Expect = new RecordedExpectation(this, false);
    }

    /// <summary>The browser's facts: the engine's <c>browser</c> and the version it reports, read on each access. Upstream's <c>metadata</c>.</summary>
    internal BidiMetadata Metadata
    {
        get
        {
            var (name, version) = _surface.Identity();
            return new BidiMetadata(name == "firefox" ? BrowserName.Firefox : BrowserName.Chromium, version);
        }
    }

    /// <summary>Viewport-level keyboard, for whatever has focus.</summary>
    internal BidiKeyboard Keyboard { get; }

    /// <summary>Pointer input from test code, in viewport CSS pixels.</summary>
    internal BidiMouse Mouse { get; }

    /// <summary>The matchers of <c>expect(context)</c>. Upstream's <c>expectation(false)</c>.</summary>
    internal IBidiBrowserExpectation Expect { get; }

    internal BidiSteps Steps => _steps;

    internal BidiSurface Surface => _surface;

    /// <summary>The tab a call that names no screen goes to, which a browser member never names. Upstream's <c>shown</c>.</summary>
    private Tab Shown(OperationContext call) => _surface.TabFor(call);

    /// <summary>Relative URLs and URL matching need the configured base; resolving the empty reference yields it, or raises <c>APP_URL_REQUIRED</c>. Upstream's <c>baseHref</c>.</summary>
    private string BaseHref() => _resolveUrl("");

    // --- navigation and reads ---

    internal Task GotoAsync(string url, GotoOptions? options, CancellationToken cancellationToken) =>
        _page.GotoAsync(url, options, cancellationToken);

    internal Task<string> UrlAsync(CancellationToken cancellationToken) => _page.UrlAsync(cancellationToken);

    internal Task<JsonElement?> EvaluateAsync(string function, object? arg, CancellationToken cancellationToken) =>
        _page.EvaluateAsync(function, arg, cancellationToken);

    /// <summary>A navigation step of the shown tab: the test's budget unless its options name one. Upstream's <c>navigation</c>.</summary>
    private Task NavigationAsync(
        string name,
        TimeSpan? timeout,
        CancellationToken cancellationToken,
        Func<Tab, OperationContext, Task> run
    ) =>
        _steps.RunAsync(
            $"context.{name}",
            "",
            timeout,
            BidiDefault.Test,
            cancellationToken,
            async call =>
            {
                await run(Shown(call), call).ConfigureAwait(false);
                return true;
            },
            ownsTimeout: true
        );

    internal Task ReloadAsync(TimeSpan? timeout, CancellationToken cancellationToken) =>
        NavigationAsync("reload", timeout, cancellationToken, (tab, call) => _surface.ReloadAsync(tab, call));

    internal Task BackAsync(TimeSpan? timeout, CancellationToken cancellationToken) =>
        NavigationAsync("back", timeout, cancellationToken, (tab, call) => _surface.TraverseAsync(tab, -1, call));

    internal Task ForwardAsync(TimeSpan? timeout, CancellationToken cancellationToken) =>
        NavigationAsync("forward", timeout, cancellationToken, (tab, call) => _surface.TraverseAsync(tab, 1, call));

    internal Task<string> TitleAsync(CancellationToken cancellationToken) =>
        _steps.RunAsync("context.title", "", null, BidiDefault.Action, cancellationToken, call =>
            _surface.TitleOfAsync(Shown(call), call)
        );

    /// <summary>Waits for the current URL to match: a string is a URL glob, resolved against the base URL. Upstream's <c>waitForURL</c>.</summary>
    internal Task WaitForUrlAsync(TextMatch url, TimeSpan? timeout, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(url);
        return _steps.RunAsync(
            "context.waitForURL",
            url.ToString(),
            timeout,
            BidiDefault.Test,
            cancellationToken,
            async call =>
            {
                var pattern = UrlGlob.UrlPattern(url.Pattern is not null ? url.Pattern : url.Text!, BaseHref);
                await PollAsync(
                        call,
                        new PollCall("context.waitForURL", false),
                        $"URL {pattern.Label}",
                        async remaining =>
                        {
                            var current = await _surface
                                .CurrentUrlAsync(Shown(call), Within(call, remaining))
                                .ConfigureAwait(false);
                            return new Sample(pattern.Matches(current), $"URL {current}");
                        }
                    )
                    .ConfigureAwait(false);
                return true;
            },
            ownsTimeout: true,
            verifies: true
        );
    }

    // --- cookies, viewport, dialogs ---

    internal Task<IReadOnlyList<Cookie>> CookiesAsync(
        IReadOnlyList<string>? urls,
        CancellationToken cancellationToken
    ) =>
        _steps.RunAsync(
            "context.cookies",
            Cookies.CookieUrlsLabel(urls),
            null,
            BidiDefault.Action,
            cancellationToken,
            async call =>
            {
                var targets = Cookies.ResolveCookieUrls(urls, _resolveUrl);
                var all = await _surface.CookiesAsync(call).ConfigureAwait(false);
                var kept = targets is null
                    ? all
                    : all.Where(cookie =>
                            targets.Any(url =>
                                Cookies.CookieMatchesUrl(
                                    new CookieScope(cookie.Domain, cookie.Path ?? "/", cookie.Secure == true),
                                    url
                                )
                            )
                        )
                        .ToList();
                return (IReadOnlyList<Cookie>)
                    [
                        .. kept.Select(cookie => new Cookie
                        {
                            Name = cookie.Name,
                            Value = cookie.Value,
                            Domain = cookie.Domain,
                            Path = cookie.Path ?? "/",
                            Expires = cookie.Expires is { } expires && expires >= 0 ? (long)Math.Floor(expires) : null,
                            HttpOnly = cookie.HttpOnly == true,
                            Secure = cookie.Secure == true,
                            SameSite = cookie.SameSite,
                        }),
                    ];
            }
        );

    internal Task SetCookiesAsync(IReadOnlyList<Cookie> cookies, CancellationToken cancellationToken) =>
        _steps.RunAsync("context.setCookies", "", null, BidiDefault.Action, cancellationToken, async call =>
        {
            Cookies.ValidateCookies(cookies);
            var scheme = new Uri(BaseHref()).Scheme == "https" ? "https" : "http";

            // The harness's URL rule decides which cookie targets are admitted; a domain cookie is checked as the origin it would be sent to.
            var stored = cookies
                .Select(cookie =>
                {
                    var target = Cookies.ResolveCookieUrl(
                        cookie.Url ?? $"{scheme}://{cookie.Domain!.TrimStart('.')}",
                        _resolveUrl
                    );
                    var (domain, path) = cookie.Url is null
                        ? (cookie.Domain!, cookie.Path ?? "/")
                        : UrlCookieScope(target);
                    return new BrowserCookie(
                        cookie.Name,
                        cookie.Value,
                        domain,
                        path,
                        cookie.Expires is null or -1 ? null : cookie.Expires,
                        cookie.HttpOnly,
                        cookie.Secure,
                        cookie.SameSite
                    );
                })
                .ToList();
            await _surface.SetCookiesAsync(stored, call).ConfigureAwait(false);
            return true;
        });

    internal Task ClearCookiesAsync(CookieFilter? options, CancellationToken cancellationToken) =>
        _steps.RunAsync("context.clearCookies", "", null, BidiDefault.Action, cancellationToken, async call =>
        {
            if (options is null || (options.Name is null && options.Domain is null && options.Path is null))
            {
                await _surface.ClearCookiesAsync(null, call).ConfigureAwait(false);
                return true;
            }

            var all = await _surface.CookiesAsync(call).ConfigureAwait(false);
            await _surface
                .ClearCookiesAsync([.. all.Where(cookie => CookieFilterMatches(options, cookie))], call)
                .ConfigureAwait(false);
            return true;
        });

    internal Task SetViewportAsync(int width, int height, CancellationToken cancellationToken) =>
        _steps.RunAsync("context.setViewport", "", null, BidiDefault.Action, cancellationToken, async call =>
        {
            if (width <= 0 || height <= 0)
            {
                throw new TestException(
                    "INVALID_ARGUMENT",
                    "context.setViewport takes { width, height }, whole CSS pixels above 0"
                );
            }

            _surface.FailOnDialog();
            await _surface
                .ResizeAsync(new E2E.Reports.ViewportSize { Width = width, Height = height }, call)
                .ConfigureAwait(false);
            return true;
        });

    /// <summary>A step, so the registration is recorded as <c>context.onDialog</c>. Upstream's <c>onDialog</c>.</summary>
    internal Task<Func<Task>> OnDialogAsync(DialogHandler handler, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(handler);
        return _steps.RunAsync("context.onDialog", "", null, BidiDefault.Action, cancellationToken, _ =>
        {
            var off = _surface.OnDialog(handler);
            return Task.FromResult<Func<Task>>(() =>
            {
                off();
                return Task.CompletedTask;
            });
        });
    }

    // --- keyboard and mouse ---

    /// <summary>One keyboard or mouse step: input to the shown tab, in turn with the gestures before it. Upstream's <c>input</c>.</summary>
    internal Task InputAsync(
        string name,
        string label,
        CancellationToken cancellationToken,
        Func<Tab, Budget, Task> send
    ) => _steps.RunAsync($"context.{name}", label, null, BidiDefault.Action, cancellationToken, async call =>
        {
            await _surface.InputAsync(name, send, call).ConfigureAwait(false);
            return true;
        });

    internal static string PlainText(object? value, string method)
    {
        if (value is Secret)
        {
            throw new ConfigurationException(
                "POLICY_DENIED",
                $"context.keyboard.{method} cannot take a secret: fill it into a field with locator.fill"
            );
        }

        return value as string
            ?? throw new TestException("INVALID_ARGUMENT", $"context.keyboard.{method} takes a string");
    }

    internal static string KeyName(string value, string method)
    {
        var name = PlainText(value, method);
        return Input.HasKey(name)
            ? name
            : throw BidiErrors.Unsupported(
                $"the keyboard has no key {JsonSerializer.Serialize(name)}: name a key such as \"Shift\" or \"Enter\", or a character of a US keyboard"
            );
    }

    internal static void Numbers(string call, params double[] values)
    {
        if (values.Any(value => !double.IsFinite(value)))
        {
            throw new TestException("INVALID_ARGUMENT", $"context.mouse.{call} takes two numbers");
        }
    }

    // --- the matchers ---

    private sealed record Sample(bool? Matches, string Observed);

    /// <summary>What names one poll: the heading of its failure, and whether it is negated.</summary>
    private sealed record PollCall(string Name, bool Negated);

    /// <summary>A read within what is left of a poll's deadline. Upstream's <c>within</c>.</summary>
    private static OperationContext Within(OperationContext call, TimeSpan remaining) =>
        call with
        {
            Timeout = remaining < TimeSpan.FromMilliseconds(1) ? TimeSpan.FromMilliseconds(1) : remaining,
        };

    /// <summary>Polls <paramref name="read"/> until it matches, or fails with the last read a little before the call's own timeout. Upstream's <c>poll</c>.</summary>
    private async Task PollAsync(OperationContext call, PollCall what, string label, Func<TimeSpan, Task<Sample>> read)
    {
        var deadline = Timing.WaitDeadline(call.Timeout ?? Time.Unbounded);
        Sample? last = null;
        await Time.PollConditionAsync(
                new PollConditionOptions
                {
                    Deadline = deadline,
                    Clock = TimeProvider.System,
                    Token = call.Signal,
                    Negated = what.Negated,
                    Evaluate = async () =>
                    {
                        // A dialog nothing answered fails this step, as it fails any other: one that opens under the wait, too.
                        _surface.FailOnDialog();
                        try
                        {
                            last = await read(deadline.Remaining(DateTimeOffset.UtcNow)).ConfigureAwait(false);
                        }
                        catch (EngineException cause) when (cause.Retryable)
                        {
                            // A read under a navigation finds no document: the next one reads the page that replaced it.
                            last = new Sample(null, last?.Observed ?? "nothing: the page was loading");
                        }

                        // One that opened while the read ran is this step's too. Outside the catch: it is no read to wait through.
                        _surface.FailOnDialog();
                        return last.Matches;
                    },
                    OnTimeout = cause =>
                    {
                        var message =
                            $"{what.Name} failed\nexpected: {(what.Negated ? "not " : "")}{label}\nobserved: {last?.Observed ?? "nothing"}";
                        return cause is null
                            ? new TestException("ASSERTION_FAILED", message)
                            : new TestException("ASSERTION_FAILED", message, cause);
                    },
                }
            )
            .ConfigureAwait(false);
    }

    private Task AssertAsync(
        bool negated,
        string matcher,
        string label,
        TimeSpan? timeout,
        CancellationToken cancellationToken,
        Func<OperationContext, PollCall, Task> body
    )
    {
        var prefix = $"expect.{(negated ? "not." : "")}";
        return _steps.RunAsync(
            $"{prefix}{matcher}",
            label,
            timeout,
            BidiDefault.Assertion,
            cancellationToken,
            async call =>
            {
                await body(call, new PollCall($"{prefix}{matcher}", negated)).ConfigureAwait(false);
                return true;
            },
            ownsTimeout: true,
            kind: StepKind.Assertion,
            verifies: true
        );
    }

    private Task ToHaveUrlAsync(
        bool negated,
        TextMatch expected,
        BidiUrlExpectOptions? options,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(expected);
        return AssertAsync(
            negated,
            "toHaveURL",
            expected.ToString(),
            options?.Timeout,
            cancellationToken,
            async (call, what) =>
            {
                var ignoreCase = options?.IgnoreCase;
                var target = BaseHref();
                object wanted = expected.Pattern is not null ? expected.Pattern : expected.Text!;
                await PollAsync(
                        call,
                        what,
                        $"URL {UrlGlob.DescribeExpectedUrl(wanted, target)}{(ignoreCase == true ? " (ignoring case)" : "")}",
                        async remaining =>
                        {
                            var url = await _surface
                                .CurrentUrlAsync(Shown(call), Within(call, remaining))
                                .ConfigureAwait(false);
                            var matches = expected.Pattern is not null
                                ? Urls.UrlMatches(url, expected.Pattern, ignoreCase)
                                : Urls.UrlMatches(url, expected.Text!, target, ignoreCase);
                            return new Sample(matches, $"URL {url}");
                        }
                    )
                    .ConfigureAwait(false);
            }
        );
    }

    private Task ToHaveTitleAsync(
        bool negated,
        TextMatch expected,
        BidiExpectOptions? options,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(expected);
        return AssertAsync(
            negated,
            "toHaveTitle",
            expected.ToString(),
            options?.Timeout,
            cancellationToken,
            async (call, what) =>
                await PollAsync(call, what, $"title {expected}", async remaining =>
                    {
                        var title = await _surface
                            .TitleOfAsync(Shown(call), Within(call, remaining))
                            .ConfigureAwait(false);
                        return new Sample(
                            TextRules.MatchesText(title, expected),
                            $"title {JsonSerializer.Serialize(title)}"
                        );
                    })
                    .ConfigureAwait(false)
        );
    }

    private Task ToHaveClassAsync(
        bool negated,
        Locator target,
        TextMatch expected,
        BidiExpectOptions? options,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(expected);
        return AssertAsync(
            negated,
            "toHaveClass",
            expected.ToString(),
            options?.Timeout,
            cancellationToken,
            async (call, what) =>
                await PollAsync(call, what, $"class {expected}", async remaining =>
                    {
                        (bool Found, string? Value) read;
                        try
                        {
                            // A locator read takes the action timeout; the poll's deadline is the tighter bound.
                            var pending = ReadClassAsync(target);
                            _ = pending.ContinueWith(
                                static task => _ = task.Exception,
                                CancellationToken.None,
                                TaskContinuationOptions.OnlyOnFaulted,
                                TaskScheduler.Default
                            );
                            read = await Time.WithTimeout(pending, remaining, () =>
                                    new EngineException(
                                        EngineErrorCodes.OperationTimeout,
                                        "class read timed out",
                                        retryable: false
                                    )
                                )
                                .ConfigureAwait(false);
                        }
                        catch (E2EException cause) when (cause.Code == "LOCATOR_NOT_FOUND")
                        {
                            return new Sample(null, "no node");
                        }

                        if (!read.Found)
                        {
                            return new Sample(null, "no node");
                        }

                        // An absent attribute is no class list at all, which '' does not match.
                        if (read.Value is not { } value)
                        {
                            return new Sample(false, "no class attribute");
                        }

                        return new Sample(
                            TextRules.MatchesText(TextRules.Normalize(value), expected),
                            $"class {JsonSerializer.Serialize(value)}"
                        );
                    })
                    .ConfigureAwait(false)
        );
    }

    /// <summary>
    /// The class attribute of one match, absent while nothing matches. A read waits for its match until the action timeout, so the poll samples
    /// absence first: a node that never arrives stays an assertion failure. Upstream's <c>readClass</c>.
    /// </summary>
    private static async Task<(bool Found, string? Value)> ReadClassAsync(Locator target)
    {
        if (await target.CountAsync().ConfigureAwait(false) == 0)
        {
            return (false, null);
        }

        return (true, await target.GetAttributeAsync("class").ConfigureAwait(false));
    }

    /// <summary>Where a cookie set for a URL applies: the URL's host, and its path up to the last slash. Upstream's <c>urlCookieScope</c>.</summary>
    private static (string Domain, string Path) UrlCookieScope(string url)
    {
        var parsed = new Uri(url);
        var slash = parsed.AbsolutePath.LastIndexOf('/');
        return (parsed.Host, slash <= 0 ? "/" : parsed.AbsolutePath[..slash]);
    }

    /// <summary>Whether a cookie matches every field of a <c>clearCookies</c> filter: a string exactly, a regular expression by test. Upstream's <c>cookieFilterMatches</c>.</summary>
    private static bool CookieFilterMatches(CookieFilter filter, BrowserCookie cookie)
    {
        static bool Field(TextMatch? wanted, string value) =>
            wanted is null
            || (
                wanted.Pattern is { } pattern
                    ? new Regex(pattern.ToString(), pattern.Options).IsMatch(value)
                    : wanted.Text == value
            );
        return Field(filter.Name, cookie.Name)
            && Field(filter.Domain, cookie.Domain)
            && Field(filter.Path, cookie.Path ?? "/");
    }

    /// <summary>The <c>expect(context)</c> matchers, each recorded as an <c>expect.&lt;matcher&gt;</c> assertion step. Upstream's <c>expectation</c>.</summary>
    private sealed class RecordedExpectation(BidiBrowser browser, bool negated) : IBidiBrowserExpectation
    {
        public IBidiBrowserExpectation Not => new RecordedExpectation(browser, !negated);

        public Task ToHaveUrlAsync(TextMatch expected, BidiUrlExpectOptions? options = null) =>
            browser.ToHaveUrlAsync(negated, expected, options, CancellationToken.None);

        public Task ToHaveTitleAsync(TextMatch expected, BidiExpectOptions? options = null) =>
            browser.ToHaveTitleAsync(negated, expected, options, CancellationToken.None);

        public Task ToHaveClassAsync(Locator target, TextMatch expected, BidiExpectOptions? options = null) =>
            browser.ToHaveClassAsync(negated, target, expected, options, CancellationToken.None);
    }
}

/// <summary>Viewport-level keyboard for the shown tab, for whatever has focus. Upstream's <c>keyboard</c> object of <c>BidiBrowser</c>.</summary>
public sealed class BidiKeyboard
{
    private readonly BidiBrowser _browser;

    internal BidiKeyboard(BidiBrowser browser) => _browser = browser;

    /// <summary>Sends one key, with its modifiers: <c>Escape</c>, <c>ControlOrMeta+A</c>, <c>Shift+Tab</c>. Upstream's <c>press</c>.</summary>
    public Task PressAsync(string key, CancellationToken cancellationToken = default) =>
        _browser.Steps.RunAsync(
            "context.keyboard.press",
            key,
            null,
            BidiDefault.Action,
            cancellationToken,
            async call =>
            {
                await _browser.Surface.PressKeyAsync(BidiBrowser.PlainText(key, "press"), call).ConfigureAwait(false);
                return true;
            }
        );

    /// <summary>Holds one key until <see cref="UpAsync"/>. Upstream's <c>down</c>.</summary>
    public Task DownAsync(string key, CancellationToken cancellationToken = default) =>
        _browser.InputAsync("keyboard.down", key, cancellationToken, (tab, budget) =>
        {
            var name = BidiBrowser.KeyName(key, "down");
            return budget.SendAsync(() => tab.Keyboard.DownAsync(name, budget.Call.Signal));
        });

    /// <summary>Releases a held key. Upstream's <c>up</c>.</summary>
    public Task UpAsync(string key, CancellationToken cancellationToken = default) =>
        _browser.InputAsync("keyboard.up", key, cancellationToken, (tab, budget) =>
        {
            var name = BidiBrowser.KeyName(key, "up");
            return budget.SendAsync(() => tab.Keyboard.UpAsync(name, budget.Call.Signal));
        });

    /// <summary>Types plain text. Never a secret: fill one with <c>locator.fill</c>. Upstream's <c>type</c>.</summary>
    public Task TypeAsync(string text, CancellationToken cancellationToken = default) =>
        _browser.InputAsync(
            "keyboard.type",
            $"{(text is null ? 0 : text.EnumerateRunes().Count()).ToString(CultureInfo.InvariantCulture)} chars",
            cancellationToken,
            (tab, budget) =>
            {
                var typed = BidiBrowser.PlainText(text, "type");
                return budget.SendAsync(() => tab.Keyboard.TypeAsync(typed, budget.Call.Signal));
            }
        );
}

/// <summary>Pointer input for the shown tab, in viewport CSS pixels. Upstream's <c>mouse</c> object of <c>BidiBrowser</c>.</summary>
public sealed class BidiMouse
{
    private readonly BidiBrowser _browser;

    internal BidiMouse(BidiBrowser browser) => _browser = browser;

    /// <summary>Moves the pointer. Upstream's <c>move</c>.</summary>
    public Task MoveAsync(double x, double y, CancellationToken cancellationToken = default) =>
        _browser.InputAsync("mouse.move", "", cancellationToken, (tab, budget) =>
        {
            BidiBrowser.Numbers("move(x, y)", x, y);
            return budget.SendAsync(() => tab.Mouse.MoveAsync(x, y, cancellationToken: budget.Call.Signal));
        });

    /// <summary>Scrolls the pointer wheel. Upstream's <c>wheel</c>.</summary>
    public Task WheelAsync(double deltaX, double deltaY, CancellationToken cancellationToken = default) =>
        _browser.InputAsync("mouse.wheel", "", cancellationToken, (tab, budget) =>
        {
            BidiBrowser.Numbers("wheel(deltaX, deltaY)", deltaX, deltaY);
            return budget.SendAsync(() => tab.Mouse.WheelAsync(deltaX, deltaY, budget.Call.Signal));
        });

    /// <summary>Presses the primary pointer button. Upstream's <c>down</c>.</summary>
    public Task DownAsync(CancellationToken cancellationToken = default) =>
        _browser.InputAsync("mouse.down", "", cancellationToken, (tab, budget) =>
            budget.SendAsync(() => tab.Mouse.DownAsync(MouseButton.Left, budget.Call.Signal))
        );

    /// <summary>Releases the primary pointer button. Upstream's <c>up</c>.</summary>
    public Task UpAsync(CancellationToken cancellationToken = default) =>
        _browser.InputAsync("mouse.up", "", cancellationToken, (tab, budget) =>
            budget.SendAsync(() => tab.Mouse.UpAsync(MouseButton.Left, budget.Call.Signal))
        );
}

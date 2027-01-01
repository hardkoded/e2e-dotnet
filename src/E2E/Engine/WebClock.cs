// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using PlaywrightClockInstallOptions = Microsoft.Playwright.ClockInstallOptions;

namespace E2E.Engine;

/// <summary>
/// A point in time for <c>Browser.Clock</c> (upstream's <c>ClockTime</c>): epoch milliseconds, a string a
/// <c>Date</c> parses, or a <see cref="DateTimeOffset"/>. A fraction of a millisecond is dropped.
/// </summary>
public readonly struct ClockTime
{
    private readonly double? _number;
    private readonly string? _text;
    private readonly DateTimeOffset? _date;

    private ClockTime(double? number, string? text, DateTimeOffset? date)
    {
        _number = number;
        _text = text;
        _date = date;
    }

    /// <summary>Epoch milliseconds.</summary>
    public static implicit operator ClockTime(long milliseconds) => new(milliseconds, null, null);

    /// <summary>Epoch milliseconds.</summary>
    public static implicit operator ClockTime(double milliseconds) => new(milliseconds, null, null);

    /// <summary>A date string, read as a JavaScript <c>Date</c> reads it: a date alone is UTC, a time without an offset is local.</summary>
    public static implicit operator ClockTime(string text) => new(null, text, null);

    /// <summary>An instant.</summary>
    public static implicit operator ClockTime(DateTimeOffset date) => new(null, null, date);

    /// <summary>An instant; a <see cref="DateTimeKind.Unspecified"/> value is local time.</summary>
    public static implicit operator ClockTime(DateTime date)
    {
        try
        {
            return new(null, null, new DateTimeOffset(date));
        }
        catch (ArgumentOutOfRangeException)
        {
            // A local time whose UTC instant is outside the range: refused later as no time at all.
            return default;
        }
    }

    internal double? Number => _number;

    internal string? Text => _text;

    internal DateTimeOffset? Date => _date;
}

/// <summary>
/// A span of time for <c>Browser.Clock</c> (upstream's <c>ClockTicks</c>): milliseconds, or an <c>'ss'</c>, <c>'mm:ss'</c>, or
/// <c>'hh:mm:ss'</c> string. A fraction of a millisecond is dropped.
/// </summary>
public readonly struct ClockTicks
{
    private readonly double? _number;
    private readonly string? _text;

    private ClockTicks(double? number, string? text)
    {
        _number = number;
        _text = text;
    }

    /// <summary>Milliseconds.</summary>
    public static implicit operator ClockTicks(long milliseconds) => new(milliseconds, null);

    /// <summary>Milliseconds.</summary>
    public static implicit operator ClockTicks(double milliseconds) => new(milliseconds, null);

    /// <summary>An <c>'ss'</c>, <c>'mm:ss'</c>, or <c>'hh:mm:ss'</c> string with every field under 60.</summary>
    public static implicit operator ClockTicks(string text) => new(null, text);

    internal double? Number => _number;

    internal string? Text => _text;
}

/// <summary>The options of <c>Browser.Clock.InstallAsync</c>.</summary>
public sealed record BrowserClockInstallOptions
{
    /// <summary>The time the fake clock starts at; the runner's now when left out.</summary>
    public ClockTime? Time { get; init; }
}

/// <summary>The clock calls a test makes (upstream's <c>ClockCall['method']</c>).</summary>
public enum ClockMethod
{
    Install,
    PauseAt,
    SetFixedTime,
    SetSystemTime,
    FastForward,
    RunFor,
    Resume,
}

/// <summary>One clock call with its argument resolved to milliseconds, as a replacement context replays it; a call that failed after Playwright logged it counts too (upstream's <c>ClockCall</c>).</summary>
public readonly record struct ClockCall(ClockMethod Method, long Ms = 0)
{
    /// <summary>The method as the API names it, as in <c>browser.clock.pauseAt</c>.</summary>
    public string Name =>
        Method switch
        {
            ClockMethod.Install => "install",
            ClockMethod.PauseAt => "pauseAt",
            ClockMethod.SetFixedTime => "setFixedTime",
            ClockMethod.SetSystemTime => "setSystemTime",
            ClockMethod.FastForward => "fastForward",
            ClockMethod.RunFor => "runFor",
            _ => "resume",
        };
}

/// <summary>The time a run of clock calls reads, without a page to ask (upstream's <c>clockModel</c>).</summary>
internal sealed class ClockModel
{
    private readonly Lock _gate = new();
    private double? _origin;
    private double _ticks;
    private double? _fixed;

    public double? Now
    {
        get
        {
            lock (_gate)
            {
                return _origin is { } origin ? _fixed ?? origin + _ticks : null;
            }
        }
    }

    public void Apply(ClockCall call)
    {
        lock (_gate)
        {
            if (call.Method is ClockMethod.Install or ClockMethod.SetSystemTime or ClockMethod.PauseAt)
            {
                _origin = call.Ms;
                _ticks = 0;
                _fixed = null;
            }
            else if (call.Method == ClockMethod.SetFixedTime)
            {
                _origin ??= 0;
                _fixed = call.Ms;
            }
            else if (call.Method != ClockMethod.Resume)
            {
                _origin ??= 0;
                _ticks += call.Ms;
            }
        }
    }
}

/// <summary>
/// <c>browser.clock</c>: Playwright's page clock, driven through the attempt's <c>BrowserContext.clock</c> (upstream's
/// <c>web/src/clock.ts</c>). What the engine adds around it: argument checks with Playwright's grammar, the step labels, the
/// log of calls a replacement context replays, and the classification of the errors Playwright throws.
/// </summary>
internal static partial class WebClock
{
    /// <summary>The range a <see cref="DateTimeOffset"/> holds, which a <see cref="DateTime"/> handed to Playwright must stay in.</summary>
    private static readonly long s_minMs = DateTimeOffset.MinValue.ToUnixTimeMilliseconds();

    private static readonly long s_maxMs = DateTimeOffset.MaxValue.ToUnixTimeMilliseconds();

    /// <summary>The contexts <see cref="PageScript.ClockControl"/> is registered on.</summary>
    private static readonly ConditionalWeakTable<IBrowserContext, IBrowserContext> s_controlled = new();

    private static readonly TimeSpan s_frameWait = TimeSpan.FromSeconds(1);

    /// <summary>The calls that run the page's timers while they move the clock.</summary>
    private static readonly HashSet<ClockMethod> RunsTimers =
    [
        ClockMethod.RunFor,
        ClockMethod.FastForward,
        ClockMethod.PauseAt,
    ];

    /// <summary>Runs in a frame's main world: the time its page clock reads, or undefined before the clock is installed there (upstream's <c>readClockNow</c>).</summary>
    public static async Task<double?> ReadClockNowAsync(IFrame frame) =>
        await PageWorld.FrameEvaluateMainWorldAsync<double?>(frame, PageScript.ReadClockNow).ConfigureAwait(false);

    /// <summary><c>pauseAt</c> to a time before the clock's current time: the test's argument, refused.</summary>
    public static TestException PausedInThePast(string label, Exception? cause = null)
    {
        var text = label + ": the time is before the clock's current time";
        return cause is null
            ? new TestException("INVALID_ARGUMENT", text)
            : new TestException("INVALID_ARGUMENT", text, cause);
    }

    /// <summary>
    /// Epoch milliseconds of <paramref name="time"/>, or <c>INVALID_ARGUMENT</c>. A string parses as a JavaScript <c>Date</c> parses it
    /// (a date alone is UTC, a time without an offset is local); an empty string, which Playwright reads as 1970, is refused. A time
    /// outside years 1 to 9999 is refused, since Playwright for .NET passes a time as a <see cref="DateTime"/>.
    /// </summary>
    public static long ClockTimeValue(string api, ClockTime time) =>
        TimeValue(time)
        ?? throw new TestException(
            "INVALID_ARGUMENT",
            api + " takes epoch milliseconds, a date string, or a valid Date, got " + Describe(time)
        );

    /// <summary>
    /// Milliseconds of <paramref name="ticks"/>, or <c>INVALID_ARGUMENT</c>: a finite number of zero or more, or Playwright's
    /// <c>'ss'</c>, <c>'mm:ss'</c>, <c>'hh:mm:ss'</c> with every field under 60.
    /// </summary>
    public static long ClockTicksValue(string api, ClockTicks ticks) =>
        TicksValue(ticks)
        ?? throw new TestException(
            "INVALID_ARGUMENT",
            api + " takes milliseconds of zero or more, or 'ss', 'mm:ss', or 'hh:mm:ss', got " + Describe(ticks)
        );

    /// <summary>The step label of a time argument, read defensively since the label runs before validation (upstream's <c>clockTimeLabel</c>).</summary>
    public static string ClockTimeLabel(ClockTime? time) =>
        time is { } given && TimeValue(given) is { } ms
            ? DateTimeOffset
                .FromUnixTimeMilliseconds(ms)
                .ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture)
            : "";

    /// <summary>The step label of a ticks argument: milliseconds, or the string as given (upstream's <c>clockTicksLabel</c>).</summary>
    public static string ClockTicksLabel(ClockTicks ticks)
    {
        if (TicksValue(ticks) is null)
        {
            return "";
        }

        return ticks.Number is { } number ? number.ToString("R", CultureInfo.InvariantCulture) + "ms" : ticks.Text!;
    }

    /// <summary>The step label of <c>install</c>: its start time, if it names one (upstream's <c>clockInstallLabel</c>).</summary>
    public static string ClockInstallLabel(BrowserClockInstallOptions? options) => ClockTimeLabel(options?.Time);

    /// <summary>
    /// Runs one logged call on a context's clock (upstream's <c>applyClockCall</c>), then times the context's
    /// <c>performance.mark</c> and <c>measure</c> on that clock, even after a failed call, which installed the clock too.
    /// </summary>
    public static async Task ApplyClockCallAsync(IBrowserContext context, ClockCall call, CancellationToken token)
    {
        try
        {
            var chromium = context.Pages.Count > 0 && PageWorld.IsChromium(context.Pages[0]);
            // A page that deleted, replaced or hid the built-ins Playwright's own clock script needs (e2e-inc/e2e#3954) runs the
            // engine's clock over CDP instead, install included: a page that replaced performance or deleted EventTarget before the
            // clock was installed must still get it at the asked time.
            var broken = false;
            if (chromium)
            {
                foreach (var page in context.Pages)
                {
                    broken |= await BreaksBuiltinsAsync(page).ConfigureAwait(false);
                }
            }

            try
            {
                if (broken)
                {
                    await ApplyFallbackClockAsync(context, call, token).ConfigureAwait(false);
                }
                else
                {
                    try
                    {
                        await CallClockAsync(context, call).ConfigureAwait(false);
                    }
                    catch (PlaywrightException ex) when (chromium && WebErrors.IsPageUtilityFailure(ex))
                    {
                        // A page timer that threw carries Playwright's utility script in its stack too, so the page is asked first.
                        var brokenByFailure = false;
                        foreach (var page in context.Pages)
                        {
                            brokenByFailure |= await BreaksBuiltinsAsync(page).ConfigureAwait(false);
                        }

                        if (!brokenByFailure)
                        {
                            throw;
                        }

                        await ApplyFallbackClockAsync(context, call, token).ConfigureAwait(false);
                    }
                }
            }
            catch
            {
                // The failed call is the one to report, over whatever a broken context refuses here.
                await ControlPerformanceAsync(context).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                throw;
            }
        }
        catch
        {
            // The failed call is the one to report, over whatever a broken context refuses here.
            await ControlPerformanceAsync(context).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            throw;
        }

        await ControlPerformanceAsync(context).ConfigureAwait(false);
    }

    /// <summary>
    /// Whether <paramref name="page"/>'s main world deleted, replaced or lexically hid a built-in Playwright's clock script needs
    /// (upstream's shadowed-page check plus replaced globals).
    /// </summary>
    private static async Task<bool> BreaksBuiltinsAsync(IPage page)
    {
        try
        {
            return await PageWorld
                .FrameEvaluateMainWorldRawAsync<bool>(
                    page.MainFrame,
                    """
                    () => {
                      try {
                        return typeof Map !== "function" || typeof Set !== "function" || typeof WeakMap !== "function"
                          || typeof Array !== "function" || typeof Object !== "function" || typeof JSON !== "object"
                          || typeof Promise !== "function" || typeof Reflect !== "object" || typeof Date !== "function"
                          || typeof MessageChannel !== "function" || typeof parseInt !== "function"
                          || typeof Element !== "function" || typeof Event !== "function" || typeof EventTarget !== "function"
                          || typeof performance?.now !== "function" || typeof performance?.addEventListener !== "function";
                      } catch {
                        return true;
                      }
                    }
                    """
                )
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is PlaywrightException or EngineException)
        {
            return false;
        }
    }

    private static async Task ApplyFallbackClockAsync(IBrowserContext context, ClockCall call, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var callValue = new Dictionary<string, object> { ["method"] = call.Name, ["ms"] = call.Ms };
        var callJson = JsonSerializer.Serialize(callValue, E2E.Internal.JsonDefaults.Options);
        var at = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        await context
            .AddInitScriptAsync(
                "(" + OwnBuiltins.WithOwnBuiltins(ClockScript.Replay) + ")(" + callJson + ", " + at + ");"
            )
            .ConfigureAwait(false);
        Exception? failure = null;
        foreach (var frame in context.Pages.SelectMany(page => page.Frames).ToArray())
        {
            token.ThrowIfCancellationRequested();
            if (!await FrameDocument.HasReadableDocumentAsync(frame).ConfigureAwait(false))
            {
                continue;
            }

            token.ThrowIfCancellationRequested();
            try
            {
                await PageWorld
                    .FrameEvaluateMainWorldAsync<System.Text.Json.JsonElement?>(frame, ClockScript.Control, callValue)
                    .ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is PlaywrightException or EngineException)
            {
                failure ??= ex;
            }
        }

        if (failure is not null)
        {
            throw failure;
        }
    }

    private static async Task CallClockAsync(IBrowserContext context, ClockCall call)
    {
        var clock = context.Clock;
        switch (call.Method)
        {
            case ClockMethod.Resume:
                await clock.ResumeAsync().ConfigureAwait(false);
                break;
            case ClockMethod.Install:
                await clock
                    .InstallAsync(new PlaywrightClockInstallOptions { TimeDate = Instant(call.Ms) })
                    .ConfigureAwait(false);
                break;
            case ClockMethod.FastForward:
                await clock.FastForwardAsync(call.Ms).ConfigureAwait(false);
                break;
            case ClockMethod.RunFor:
                await clock.RunForAsync(call.Ms).ConfigureAwait(false);
                break;
            case ClockMethod.PauseAt:
                await clock.PauseAtAsync(Instant(call.Ms)).ConfigureAwait(false);
                break;
            case ClockMethod.SetFixedTime:
                await clock.SetFixedTimeAsync(Instant(call.Ms)).ConfigureAwait(false);
                break;
            default:
                await clock.SetSystemTimeAsync(Instant(call.Ms)).ConfigureAwait(false);
                break;
        }
    }

    /// <summary>
    /// Classifies a failed clock call. A timeout, a closed context, a crash, or a lost connection is the engine's
    /// (<see cref="WebErrors.Translate"/>). <c>pauseAt</c> before the clock's current time is the test's argument. Anything else a call
    /// that runs timers reports was thrown by page code one of them ran: <c>EVALUATE_FAILED</c>, as Playwright's own <c>runFor</c>
    /// rejects with it (upstream's <c>translateClockError</c>).
    /// </summary>
    public static Exception TranslateClockError(Exception cause, string label, ClockMethod method)
    {
        // The first line, without Playwright's `clock.runFor: ` prefix; the rest is the stack of its injected clock.
        var first = WebErrors.Message(cause).Split('\n', 2)[0].TrimEnd('\r');
        first = PrefixPattern().Replace(first, "");
        if (cause is E2EException)
        {
            return cause;
        }

        if (cause is TimeoutException || ClosedPattern().IsMatch(first) || !RunsTimers.Contains(method))
        {
            return WebErrors.Translate(cause, label);
        }

        // Only pauseAt moves the clock to a time; runFor and fastForward take ticks, refused below zero.
        if (
            method == ClockMethod.PauseAt
            && first is "Error: Cannot fast-forward to the past" or "Error: the time is before the clock's current time"
        )
        {
            return PausedInThePast(label, cause);
        }

        return new TestException("EVALUATE_FAILED", label + ": a page timer threw: " + first, cause);
    }

    /// <summary>
    /// Registers <see cref="PageScript.ClockControl"/> once per context, after Playwright's clock script, which the context's
    /// first clock call registered, and runs it in the documents already open.
    /// </summary>
    private static async Task ControlPerformanceAsync(IBrowserContext context)
    {
        if (s_controlled.TryGetValue(context, out _))
        {
            return;
        }

        await context.AddInitScriptAsync("(" + PageScript.ClockControl + ")();").ConfigureAwait(false);
        s_controlled.TryAdd(context, context);
        await Task.WhenAll(context.Pages.SelectMany(page => page.Frames).Select(ControlFrameAsync))
            .ConfigureAwait(false);
    }

    private static async Task ControlFrameAsync(IFrame frame)
    {
        // A lazy frame that never loads has no document to answer, and the init script reaches the one it gets later.
        var evaluation = PageWorld.FrameRunMainWorldAsync(frame, PageScript.ClockControl);
        try
        {
            await evaluation.WaitAsync(s_frameWait).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is TimeoutException || WebErrors.IsPlaywright(ex))
        {
            _ = evaluation.ContinueWith(
                static task => task.Exception,
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted,
                TaskScheduler.Default
            );
        }
    }

    private static DateTime Instant(long ms) => DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime;

    /// <summary>Epoch milliseconds of a time inside the range a <see cref="DateTimeOffset"/> holds, or null.</summary>
    private static long? TimeValue(ClockTime time)
    {
        if (time.Number is { } number)
        {
            if (!double.IsFinite(number) || number < s_minMs || number > s_maxMs)
            {
                return null;
            }

            return (long)Math.Floor(number);
        }

        if (time.Date is { } date)
        {
            return date.ToUnixTimeMilliseconds();
        }

        if (time.Text is { } text && !string.IsNullOrWhiteSpace(text))
        {
            return ParseDate(text.Trim());
        }

        return null;
    }

    /// <summary>A string as a JavaScript <c>new Date(string)</c> reads it, or null.</summary>
    private static long? ParseDate(string text)
    {
        var styles = DateTimeStyles.AllowWhiteSpaces;

        // The reduced ISO date forms (`2024`, `2024-02`) are UTC too; normalize them to a full date .NET reads.
        if (ReducedDatePattern().IsMatch(text))
        {
            text = text.Length == 4 ? text + "-01-01" : text + "-01";
        }

        // A date-only ISO string is UTC in JavaScript; every other form without an offset is local time.
        styles |= DateOnlyPattern().IsMatch(text) ? DateTimeStyles.AssumeUniversal : DateTimeStyles.AssumeLocal;
        return DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, styles, out var parsed)
            ? parsed.ToUnixTimeMilliseconds()
            : null;
    }

    private static long? TicksValue(ClockTicks ticks)
    {
        if (ticks.Number is { } number)
        {
            // Playwright for .NET takes whole milliseconds, which a long holds.
            return double.IsFinite(number) && number >= 0 && number < long.MaxValue ? (long)Math.Floor(number) : null;
        }

        if (ticks.Text is not { } text || !TicksPattern().IsMatch(text))
        {
            return null;
        }

        var seconds = 0L;
        foreach (var part in text.Split(':'))
        {
            var field = long.Parse(part, CultureInfo.InvariantCulture);
            if (field >= 60)
            {
                return null;
            }

            seconds = (seconds * 60) + field;
        }

        return seconds * 1000;
    }

    /// <summary>How a refused argument reads in its error message (upstream's <c>describe</c>).</summary>
    private static string Describe(ClockTime time) =>
        time.Text is { } text ? JsonSerializer.Serialize(text)
        : time.Number is { } number ? number.ToString("R", CultureInfo.InvariantCulture)
        : time.Date is not null ? "an object"
        : "null";

    private static string Describe(ClockTicks ticks) =>
        ticks.Text is { } text ? JsonSerializer.Serialize(text)
        : ticks.Number is { } number ? number.ToString("R", CultureInfo.InvariantCulture)
        : "null";

    [GeneratedRegex(@"^([0-9][0-9]:){0,2}[0-9][0-9]?\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex TicksPattern();

    [GeneratedRegex(@"^[0-9]{4}(-[0-9][0-9]){2}\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex DateOnlyPattern();

    [GeneratedRegex(@"^[0-9]{4}(-[0-9][0-9])?\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ReducedDatePattern();

    /// <summary>Playwright's own prefix of a clock error, which the page's timer error never has.</summary>
    [GeneratedRegex(
        @"^(?:browserContext\.)?clock\.\w+: ",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex PrefixPattern();

    /// <summary>
    /// A browser, context, page, or protocol session that went away under the call, read at the start of the error's first line,
    /// where Playwright puts its own errors: a page timer's error starts with its name (<c>Error: ...</c>) and never matches,
    /// whatever its message says.
    /// </summary>
    [GeneratedRegex(
        @"^(?:Target page, context or browser has been closed|Target (?:closed|crashed)|Page crashed|Session closed|Connection closed|Browser closed|Browser has been disconnected|browser has disconnected|Protocol error \()",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex ClosedPattern();
}

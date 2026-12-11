// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.CompilerServices;

namespace E2E.Engine;

/// <summary>What <see cref="EngineExtend.CustomLocator"/> takes beside the screen and the query. Upstream's <c>CustomLocatorOptions</c>.</summary>
public sealed record CustomLocatorOptions
{
    /// <summary>
    /// A test's locator to run the query from each node of, as a platform chains one selector after another. One from another engine session,
    /// or from another screen than the one given when both name one, is <c>INVALID_LOCATOR</c> naming <see cref="Api"/>.
    /// </summary>
    public Locator? Within { get; init; }

    /// <summary>The member named in an <c>INVALID_LOCATOR</c>, such as <c>screen.locator({ within })</c>; <c>customLocator</c> when absent.</summary>
    public string? Api { get; init; }
}

/// <summary>
/// Helpers an engine's <see cref="EngineSessionHandle.Extend"/> builds its members with: none needs a handle or an attempt, since each reads what
/// it needs off the screen it is given. Upstream's <c>engine/extend.ts</c>. .NET-only holder name: C# has no free functions.
/// </summary>
public static class EngineExtend
{
    private static readonly ConditionalWeakTable<object, Lazy<object>> Expectations = new();

    /// <summary>
    /// Attaches an expectation surface to an extension member, so the harness's <c>expect(member)</c> returns it. <paramref name="matchers"/>
    /// runs on the first read, once. Upstream's <c>expectable</c>.
    /// </summary>
    /// <returns><paramref name="target"/>.</returns>
    public static T Expectable<T>(T target, Func<object> matchers)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(matchers);
        Expectations.AddOrUpdate(target, new Lazy<object>(matchers, LazyThreadSafetyMode.ExecutionAndPublication));
        return target;
    }

    /// <summary>
    /// The expectation surface <see cref="Expectable{T}"/> attached to <paramref name="member"/>, or null. .NET-only: the reading half of
    /// upstream's <c>expectationBrand</c> slot, which the harness's <c>expect</c> reads.
    /// </summary>
    internal static object? ExpectationOf(object member) =>
        Expectations.TryGetValue(member, out var surface) ? surface.Value : null;

    /// <summary>
    /// A locator for an engine's own query (a <c>custom</c> node), on <paramref name="screen"/>: through the screen's scope when it is a scoped
    /// one (<see cref="ScopeScreen"/>). With <see cref="CustomLocatorOptions.Within"/>, within that locator instead, checked as a locator passed
    /// to <paramref name="screen"/> is. Upstream's <c>customLocator</c>.
    /// </summary>
    /// <exception cref="TestException"><c>INVALID_LOCATOR</c>: the <see cref="CustomLocatorOptions.Within"/> locator belongs to another screen or another engine session.</exception>
    public static Locator CustomLocator(
        Screen screen,
        LocatorExpression expression,
        CustomLocatorOptions? options = null
    )
    {
        ArgumentNullException.ThrowIfNull(screen);
        ArgumentNullException.ThrowIfNull(expression);
        if (options?.Within is not { } within)
        {
            return new Locator(screen, screen.Scoped(expression));
        }

        screen.OwnLocator(within, options.Api ?? "customLocator");
        return new Locator(screen, Within(expression, within.Query));
    }

    /// <summary>
    /// A screen whose every query is wrapped by <paramref name="wrap"/>, such as a query inside a nested document or a WebView, on top of
    /// whatever scope <paramref name="screen"/> has. Upstream's <c>scopeScreen</c>.
    /// </summary>
    public static Screen ScopeScreen(Screen screen, Func<LocatorExpression, LocatorExpression> wrap)
    {
        ArgumentNullException.ThrowIfNull(screen);
        ArgumentNullException.ThrowIfNull(wrap);
        return new Screen(screen, expression => screen.Scoped(wrap(expression)));
    }

    /// <summary>Runs <paramref name="expression"/> within <paramref name="scope"/> when it names no scope of its own. Upstream's <c>within</c>.</summary>
    private static LocatorExpression Within(LocatorExpression expression, LocatorExpression? scope) =>
        scope is null || expression.Parent is not null ? expression : expression with { Parent = scope };
}

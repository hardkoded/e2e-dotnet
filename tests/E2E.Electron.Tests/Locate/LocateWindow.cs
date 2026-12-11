// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using ElectronLocate = E2E.Electron.Locate;
using WindowRegistry = E2E.Electron.Windows;

namespace E2E.Electron.Tests.Locate;

/// <summary>
/// The window and the helpers at the top of upstream's <c>tests/integration/locate.test.ts</c>: one hidden Electron window per test class
/// (upstream's <c>beforeAll</c> and <c>afterAll</c>), <c>text</c>, <c>role</c>, <c>css</c>, and <c>locate</c>.
/// </summary>
public sealed class LocateWindow : IAsyncLifetime
{
    private TestWindow? _opened;

    internal DevTools DevTools { get; } = new();

    internal WindowRegistry Windows { get; } = new();

    internal AppWindow Window { get; private set; } = null!;

    internal TestWindow Opened => _opened ?? throw new InvalidOperationException("The window opens before the tests.");

    internal ReadContext Context => new("data-testid", [Window]);

    public async Task InitializeAsync()
    {
        _opened = await TestWindow.OpenTestWindowAsync();
        Window = Windows.Add(_opened.Page)!;
    }

    public async Task DisposeAsync()
    {
        if (_opened is not null)
        {
            await _opened.DisposeAsync();
        }
    }

    internal static LocatorExpression Role(string value, string? name) =>
        LocatorExpression.ForRole(value, name is null ? null : TextMatch.FromString(name), new RoleOptions());

    internal static LocatorExpression Text(string value) =>
        LocatorExpression.For("text", TextMatch.FromString(value), new TextMatchOptions(), "value");

    internal static LocatorExpression TestId(string value) =>
        LocatorExpression.For("testid", TextMatch.FromString(value), new TextMatchOptions(), "value");

    internal static LocatorExpression Css(string selector) => global::E2E.Electron.Locate.SelectorExpression(selector);

    /// <summary>Upstream's <c>locate</c>.</summary>
    internal async Task<IReadOnlyList<SemanticNode>> LocateAsync(LocatorExpression expression) =>
        (await ElectronLocate.LocateInAsync(DevTools, Window, expression, Context)).Nodes;
}

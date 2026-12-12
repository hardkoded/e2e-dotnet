// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using E2E.Engine;

namespace E2E.Bidi;

/// <summary>Who opened a tab: the attempt (its own page, <c>newTab</c>), the attempt behind the others (<c>blank</c>, for <c>newScreen</c>), or the app (<c>window.open</c>, a link with a target). Upstream's <c>TabOrigin</c>.</summary>
internal enum TabOrigin
{
    /// <summary>The attempt opened it.</summary>
    Attempt,

    /// <summary>The attempt opened it behind the others.</summary>
    Blank,

    /// <summary>The app opened it.</summary>
    App,
}

/// <summary>
/// The tabs of one attempt, in the order they opened: which one is shown (where a call that names no screen goes), which one is first
/// (<see cref="OperationContext.FirstScreen"/>, where the test's <c>screen</c> goes), and the id each has as a screen of the engine contract.
/// The web engine keeps the same rules in its own <c>TabSet</c>. Port of upstream's <c>packages/bidi/src/tab-set.ts</c>.
/// </summary>
internal sealed class TabSet
{
    /// <summary>What a call with no open tab fails with, in the words of the web engine. Upstream's <c>NO_TAB_OPEN</c>.</summary>
    public const string NoTabOpen = "no app page is open; call app.open() or context.goto() first";

    private readonly Lock _gate = new();
    private readonly Dictionary<Tab, string> _ids = [];
    private readonly Dictionary<string, Tab> _byId = new(StringComparer.Ordinal);
    private List<Tab> _list = [];

    /// <summary>Counts the tabs of the attempt, so an id is never given twice in it.</summary>
    private int _ordinal;

    /// <summary>Kept once it has closed, so a call naming it fails instead of reading another tab.</summary>
    private Tab? _first;

    private Tab? _current;

    /// <summary>The open tabs, in the order they opened. Upstream's <c>open</c>.</summary>
    public IReadOnlyList<Tab> Open
    {
        get
        {
            lock (_gate)
            {
                return [.. _list];
            }
        }
    }

    /// <summary>
    /// Whether any tab is open. A tab is dropped as the browser says it closed, so none closes a turn before it leaves the list, as a page
    /// of the web engine does. Upstream's <c>anyOpen</c>.
    /// </summary>
    public bool AnyOpen
    {
        get
        {
            lock (_gate)
            {
                return _list.Count > 0;
            }
        }
    }

    /// <summary>The tab a call that names no screen reads and acts on. Upstream's <c>shown</c>.</summary>
    public Tab? Shown
    {
        get
        {
            lock (_gate)
            {
                return _current;
            }
        }
    }

    /// <summary>
    /// Takes a tab that opened. One the attempt opened is the first when there has been none, or none is open, whatever closed before it.
    /// One the app opened never is: whether it opened before or after the last tab closed is the browser's event order, which decides
    /// nothing here. Nor is a <see cref="TabOrigin.Blank"/> one, which <c>context.newScreen()</c> opened behind the others: the tab it opened
    /// behind can close while it opens. Upstream's <c>add</c>.
    /// </summary>
    public void Add(Tab tab, TabOrigin origin)
    {
        ArgumentNullException.ThrowIfNull(tab);
        lock (_gate)
        {
            if (origin == TabOrigin.Attempt && (_first is null || _list.Count == 0))
            {
                _first = tab;
            }

            _ordinal += 1;
            var id = $"tab-{_ordinal.ToString(CultureInfo.InvariantCulture)}";
            _ids[tab] = id;
            _byId[id] = tab;
            _list.Add(tab);
        }
    }

    /// <summary>Shows an open tab: the calls that name no screen go to it from now on. Upstream's <c>show</c>.</summary>
    public void Show(Tab tab)
    {
        ArgumentNullException.ThrowIfNull(tab);
        lock (_gate)
        {
            if (!_ids.ContainsKey(tab))
            {
                throw NotOpen();
            }

            _current = tab;
        }
    }

    /// <summary>Shows a tab as the first of a fresh start: a restart's, which closes the ones before it. Upstream's <c>startOver</c>.</summary>
    public void StartOver(Tab tab)
    {
        lock (_gate)
        {
            Show(tab);
            _first = tab;
        }
    }

    /// <summary>Forgets a tab that closed, or is being closed. When it was shown, the one before it is shown next. Upstream's <c>drop</c>.</summary>
    public void Drop(Tab tab)
    {
        ArgumentNullException.ThrowIfNull(tab);
        lock (_gate)
        {
            tab.Closed = true;
            tab.Forget();
            if (!_ids.Remove(tab, out var id))
            {
                return;
            }

            _byId.Remove(id);
            var index = _list.IndexOf(tab);
            _list.RemoveAt(index);
            if (_current == tab)
            {
                _current = _list.Count == 0 ? null : _list[Math.Max(0, index - 1)];
            }
        }
    }

    /// <summary>Forgets every tab: the user context they were in is going away. Upstream's <c>dropAll</c>.</summary>
    public void DropAll()
    {
        lock (_gate)
        {
            foreach (var tab in _list)
            {
                tab.Closed = true;
                tab.Forget();
            }

            _list = [];
            _ids.Clear();
            _byId.Clear();
            _current = null;
            _first = null;
        }
    }

    /// <summary>Starts the ids over, for the next attempt. Upstream's <c>endAttempt</c>.</summary>
    public void EndAttempt()
    {
        lock (_gate)
        {
            DropAll();
            _ordinal = 0;
        }
    }

    /// <summary>
    /// The open tab a screen id names, <see cref="OperationContext.FirstScreen"/> among them. A tab that closed is never answered with
    /// another. With no tab open the first one is not lost: the next one the attempt opens takes its place. Upstream's <c>named</c>.
    /// </summary>
    public Tab Named(string screen)
    {
        ArgumentNullException.ThrowIfNull(screen);
        lock (_gate)
        {
            if (screen == OperationContext.FirstScreen && (_first is null || _list.Count == 0))
            {
                throw BidiErrors.InvalidState(NoTabOpen);
            }

            var tab = screen == OperationContext.FirstScreen ? _first : _byId.GetValueOrDefault(screen);
            return tab is null || !_ids.ContainsKey(tab) ? throw ClosedScreen(screen) : tab;
        }
    }

    /// <summary>The id an open tab has as a screen. Upstream's <c>idOf</c>.</summary>
    public string IdOf(Tab tab)
    {
        ArgumentNullException.ThrowIfNull(tab);
        lock (_gate)
        {
            return _ids.TryGetValue(tab, out var id) ? id : throw NotOpen();
        }
    }

    /// <summary>Whether a tab is the first of the attempt. Upstream's <c>isFirst</c>.</summary>
    public bool IsFirst(Tab tab)
    {
        lock (_gate)
        {
            return _first == tab;
        }
    }

    /// <summary>The failure of a call that names a tab that closed, or an id that names none: the two read the same once a tab is forgotten. Upstream's <c>closedScreen</c>.</summary>
    private static TestException ClosedScreen(string screen) =>
        new(
            "ACTION_FAILED",
            $"{(screen == OperationContext.FirstScreen ? "the first screen, the one `screen` stays on," : "the screen")} has closed; context.screens() lists the open ones"
        );

    /// <summary>Upstream's <c>notOpen</c>.</summary>
    private static TestException NotOpen() => new("ACTION_FAILED", "the tab has closed");
}

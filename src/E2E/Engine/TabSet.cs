// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using Microsoft.Playwright;

namespace E2E.Engine;

/// <summary>Who opened a tab: the attempt (its own page, <c>newTab</c>, <c>screens.open</c>), or the app (<c>window.open</c>, a link with a target). Upstream's <c>TabOrigin</c>.</summary>
internal enum TabOrigin
{
    /// <summary>The attempt opened it.</summary>
    Attempt,

    /// <summary>The app opened it.</summary>
    App,

    /// <summary>The attempt reopened the first tab while others stayed open (upstream's <c>'first'</c>).</summary>
    First,
}

/// <summary>
/// The tabs of one attempt, in the order they opened: which one is first (<see cref="OperationContext.FirstScreen"/>, where the test's
/// <c>screen</c> goes), and the id each has as a screen of the engine contract. Which one is shown is the session binding's page, so
/// the session keeps it. Upstream's <c>TabSet</c> (<c>web/src/tab-set.ts</c>).
/// </summary>
internal sealed class TabSet
{
    /// <summary>What a call with no open page fails with (upstream's <c>NO_PAGE_OPEN</c>, <c>tab-target.ts</c>).</summary>
    public const string NoPageOpen = "no app page is open; call app.open() or context.goto() first";

    private readonly Lock _gate = new();
    private readonly Dictionary<AttemptTab, string> _ids = [];
    private readonly Dictionary<string, AttemptTab> _byId = new(StringComparer.Ordinal);
    private List<AttemptTab> _list = [];

    // Counts the tabs of the attempt, so an id is never given twice in it.
    private int _ordinal;

    // Kept once it has closed, so a call naming it fails instead of reading another tab.
    private AttemptTab? _first;

    /// <summary>The tabs whose close has not been read yet, in the order they opened.</summary>
    public IReadOnlyList<AttemptTab> Open
    {
        get
        {
            lock (_gate)
            {
                return [.. _list];
            }
        }
    }

    /// <summary>Whether any tab has a page that is still open: a page can close a turn before its tab is dropped.</summary>
    public bool AnyOpen
    {
        get
        {
            lock (_gate)
            {
                return AnyOpenLocked();
            }
        }
    }

    /// <summary>Whether the first tab is open (upstream's <c>firstOpen</c>).</summary>
    public bool FirstOpen
    {
        get
        {
            lock (_gate)
            {
                return _first is { } first && _ids.ContainsKey(first) && !first.Page.IsClosed;
            }
        }
    }

    /// <summary>The failure of a call that names a tab that closed, or an id that names none: the two read the same once a tab is forgotten (upstream's <c>closedScreen</c>).</summary>
    public static TestException ClosedScreen(string screen) =>
        new(
            "ACTION_FAILED",
            (screen == OperationContext.FirstScreen ? "the first screen, the one `screen` stays on," : "the screen")
                + " has closed; context.screens() lists the open ones"
        );

    /// <summary>
    /// Takes a tab that opened. One the attempt opened is the first when there has been none, or none is open, whatever closed before it.
    /// One the app opened never is: whether it opened before or after the last tab closed is the browser's event order, which decides
    /// nothing here.
    /// </summary>
    public void Add(AttemptTab tab, TabOrigin origin)
    {
        lock (_gate)
        {
            if (origin == TabOrigin.First || (origin == TabOrigin.Attempt && (_first is null || !AnyOpenLocked())))
            {
                _first = tab;
            }

            _ordinal++;
            var id = "tab-" + _ordinal.ToString(CultureInfo.InvariantCulture);
            _ids[tab] = id;
            _byId[id] = tab;
            _list.Add(tab);
        }
    }

    /// <summary>Forgets a tab that closed, with the nodes read on it.</summary>
    public void Drop(AttemptTab tab)
    {
        lock (_gate)
        {
            tab.Refs.Clear();
            if (!_ids.Remove(tab, out var id))
            {
                return;
            }

            _byId.Remove(id);
            _list.Remove(tab);
        }
    }

    /// <summary>Forgets every tab, and with them the first: the next one the attempt opens is the first.</summary>
    public void DropAll()
    {
        lock (_gate)
        {
            foreach (var tab in _list)
            {
                tab.Refs.Clear();
            }

            _list = [];
            _ids.Clear();
            _byId.Clear();
            _first = null;
        }
    }

    /// <summary>
    /// The tab a screen id names, <see cref="OperationContext.FirstScreen"/> among them. A tab that closed is never answered with another.
    /// With no tab open the first one is not lost: the next one the attempt opens takes its place.
    /// </summary>
    public AttemptTab Named(string screen)
    {
        lock (_gate)
        {
            if (screen == OperationContext.FirstScreen && (_first is null || !AnyOpenLocked()))
            {
                throw new EngineException(EngineErrorCodes.InvalidState, NoPageOpen);
            }

            var tab = screen == OperationContext.FirstScreen ? _first : _byId.GetValueOrDefault(screen);
            if (tab is null || !_ids.ContainsKey(tab))
            {
                throw ClosedScreen(screen);
            }

            return tab;
        }
    }

    /// <summary>The tab whose page is <paramref name="page"/>, if it is one of the attempt's.</summary>
    public AttemptTab? Find(IPage page)
    {
        lock (_gate)
        {
            return _list.Find(tab => ReferenceEquals(tab.Page, page));
        }
    }

    public bool Has(AttemptTab tab)
    {
        lock (_gate)
        {
            return _ids.ContainsKey(tab);
        }
    }

    /// <summary>The id an open tab has as a screen.</summary>
    public string IdOf(AttemptTab tab)
    {
        lock (_gate)
        {
            return _ids.TryGetValue(tab, out var id)
                ? id
                : throw new TestException("ACTION_FAILED", "the tab has closed");
        }
    }

    public bool IsFirst(AttemptTab tab)
    {
        lock (_gate)
        {
            return ReferenceEquals(_first, tab);
        }
    }

    private bool AnyOpenLocked() => _list.Exists(tab => !tab.Page.IsClosed);
}

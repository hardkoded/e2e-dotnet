// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using Microsoft.Playwright;

namespace E2E.Engine;

/// <summary>What <see cref="TabTarget"/> asks of the session that resolved it (upstream's <c>AttemptSession</c> methods <c>token</c>, <c>check</c>, <c>shownTab</c>, <c>isOpen</c>, <c>tabClosed</c>).</summary>
internal interface ITabHost
{
    /// <summary>The connection generation a read belongs to.</summary>
    object Token();

    /// <summary>Rejects work that belongs to a superseded connection or an ended attempt.</summary>
    void Check(object token);

    /// <summary>The tab the attempt shows, if a page is open.</summary>
    AttemptTab? ShownTab();

    /// <summary>Whether the tab is one of the attempt's and its page is open.</summary>
    bool IsOpen(AttemptTab tab);

    /// <summary>Whether the page closed as a tab does, rather than with the connection.</summary>
    bool TabClosed(IPage page);
}

/// <summary>
/// The tab one engine call reads or acts on: the tab shown when the call names no screen, else the tab it names
/// (<see cref="OperationContext.Screen"/>), which stays in the background. References, observation turns, and freshness are the tab's own,
/// so calls on two tabs interleave without superseding each other. Upstream's <c>TabTarget</c> (<c>web/src/tab-target.ts</c>).
/// </summary>
internal sealed class TabTarget
{
    private readonly ITabHost _session;
    private readonly object _connection;
    private readonly bool _named;

    /// <summary><paramref name="named"/> when the call names the tab, so that it holds whichever tab is shown.</summary>
    public TabTarget(ITabHost session, AttemptTab tab, bool named)
    {
        _session = session;
        _named = named;
        Tab = tab;
        Page = tab.Page;
        _connection = session.Token();
    }

    public AttemptTab Tab { get; }

    /// <summary>The tab's page when the call started; a reconnect gives the tab another.</summary>
    public IPage Page { get; }

    public RefRegistry Refs => Tab.Refs;

    /// <summary>The same call on the page its tab has now, after a crashed one was replaced.</summary>
    public TabTarget OnNewPage() => new(_session, Tab, _named);

    /// <summary>
    /// Rejects work that outlived what it read: a superseded connection, an ended attempt, a tab that closed, or, for a call that named no
    /// screen, another tab shown in its place.
    /// </summary>
    public void Check()
    {
        _session.Check(_connection);
        var current = _named ? _session.IsOpen(Tab) : ReferenceEquals(_session.ShownTab(), Tab);
        if (!current || !ReferenceEquals(Tab.Page, Page))
        {
            throw new EngineException(
                EngineErrorCodes.NodeStale,
                "the tab changed while reading the screen",
                retryable: true
            );
        }
    }

    /// <summary>
    /// A check for between the steps of one input: a delayed focus read or key must not continue input past the operation's end, into a
    /// retired connection, or onto another tab.
    /// </summary>
    public Action Checkpoint(OperationBudget budget, CancellationToken cancellationToken) =>
        () =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            budget.ThrowIfExpired();
            Check();
        };

    /// <summary>Whether the tab closed as a tab does, rather than with the connection.</summary>
    public bool Closed() => _session.TabClosed(Page);

    /// <summary>An observation commits its references and freshness together, against the tab it read.</summary>
    public void Observed()
    {
        Check();
        Tab.Observed = true;
    }

    /// <summary>Observation-backed pointer and keyboard input needs evidence captured after recovery.</summary>
    public void RequireObservation()
    {
        if (!Tab.Observed)
        {
            throw new EngineException(
                EngineErrorCodes.NodeStale,
                "observe the screen again after CDP recovery before acting",
                retryable: true
            );
        }
    }

    /// <summary>
    /// Runs one observation of the tab after every earlier one of it has finished, so each publishes its references in turn instead of the
    /// later one superseding a capture still in flight. Another tab's observations are not waited for. Time spent waiting comes out of the
    /// operation's (upstream's <c>observeInTurn</c>).
    /// </summary>
    public async Task<T> ObserveInTurnAsync<T>(OperationBudget budget, Func<Task<T>> capture)
    {
        var mine = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task before;
        lock (Tab)
        {
            before = Tab.Observing;
            Tab.Observing = Task.WhenAll(before, mine.Task);
        }

        try
        {
            await budget.WithinAsync(before).ConfigureAwait(false);
            return await capture().ConfigureAwait(false);
        }
        finally
        {
            mine.SetResult();
        }
    }
}

// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E;

/// <summary>
/// A screen of an engine that has more than one: a tab on the web, a window on Electron and the desktop. Every call goes to this screen, whichever one is
/// active. Upstream's <c>WindowScreen</c> (<c>types.ts</c>), the <c>asWindowScreen</c> of <c>run/context.ts</c>.
/// </summary>
public class WindowScreen : Screen
{
    private readonly string _id;

    /// <summary>The window screen <paramref name="id"/> names, over <paramref name="engine"/>, which names it (<see cref="OperationContext.FirstScreen"/> for the pinned one).</summary>
    internal WindowScreen(Screen screen, LocatorEngine engine, string id)
        : base(screen, engine)
    {
        _id = id;
        _logs = new Lazy<(LogStream<LogEntry> Logs, LogStream<AppError> Errors)>(Streams);
    }

    /// <summary>The first screen of an attempt, which owns its state: <paramref name="engine"/> names <see cref="OperationContext.FirstScreen"/>.</summary>
    internal WindowScreen(
        LocatorEngine engine,
        Action verified,
        SoftFailures? softFailures,
        Func<LocatorAction.Swipe, OperationContext, CancellationToken, Task>? swipe
    )
        : base(engine, verified, softFailures, swipe)
    {
        _id = OperationContext.FirstScreen;
        _logs = new Lazy<(LogStream<LogEntry> Logs, LogStream<AppError> Errors)>(Streams);
    }

    /// <summary>The engine's id for this screen, or <see cref="OperationContext.FirstScreen"/> for the pinned one.</summary>
    internal string Id => _id;

    /// <summary>
    /// What the app wrote to its console on this screen during the attempt, as <see cref="App.Logs"/> keeps it. A screen that has closed keeps its
    /// entries. Needs an engine that declares <see cref="EngineCapabilities.Logs"/>; any other fails with <c>UNSUPPORTED_CAPABILITY</c>. Upstream's <c>screen.logs</c>.
    /// </summary>
    public LogStream<LogEntry> Logs => _logs.Value.Logs;

    /// <summary>
    /// The errors nothing caught on this screen during the attempt, as <see cref="App.Errors"/> keeps them. Needs an engine that declares
    /// <see cref="EngineCapabilities.Errors"/>; any other fails with <c>UNSUPPORTED_CAPABILITY</c>. Upstream's <c>screen.errors</c>.
    /// </summary>
    public LogStream<AppError> Errors => _logs.Value.Errors;

    // Built on first read, once the attempt's step recorder and session are on the engine: the screen's views over the attempt's app log store,
    // of one screen, named by the engine id or FIRST_SCREEN (upstream's windowMembers in run/context.ts).
    private readonly Lazy<(LogStream<LogEntry> Logs, LogStream<AppError> Errors)> _logs;

    private (LogStream<LogEntry> Logs, LogStream<AppError> Errors) Streams() =>
        (Engine.Steps?.AppLogs ?? new AppLogStore(text => text, text => text)).Streams(
            new LogViewParts("screen", _id, Engine.Steps, Engine.Session)
        );

    /// <inheritdoc/>
    internal override App LifecycleOf(string api) => base.LifecycleOf(api).OnScreen(_id);

    /// <summary>What the engine adds to this screen, set by the context that made it.</summary>
    internal EngineMembers? EngineMembers
    {
        get;
        set
        {
            field = value;
            KeyboardHook = value?.KeyboardHook;
        }
    }

    /// <summary>
    /// What the engine adds to this screen (<see cref="EngineMembersSpec.Screen"/>), as <typeparamref name="T"/>, the type it declares: the web and Electron
    /// engines' <c>url</c>, <c>locator</c>, and <c>evaluate</c> on this window. Every call names this screen, whichever one is active. Built on first read
    /// and kept. Throws <c>UNSUPPORTED_CAPABILITY</c> when the engine adds none. Upstream's <c>addMembers</c> copies them onto the screen; a C# object takes
    /// no members at run time.
    /// </summary>
    public T Members<T>()
        where T : class => (EngineMembers ?? E2E.EngineMembers.None("each screen")).Get<T>("screen.Members");

    private ISessionWindows Windows =>
        Engine.Windows
        ?? throw new InvalidOperationException("a window screen needs an engine session that lists screens");

    private async Task<EngineScreen?> FindAsync(CancellationToken cancellationToken)
    {
        var listed = await Windows.ListAsync(Operation(cancellationToken)).ConfigureAwait(false);
        return listed.FirstOrDefault(each => _id == OperationContext.FirstScreen ? each.First : each.Id == _id);
    }

    private OperationContext Operation(CancellationToken cancellationToken) =>
        Engine.OperationWithin(Engine.DeadlineFor()) with
        {
            Signal = Engine.Token(cancellationToken),
        };

    /// <summary>The title as a user reads it: the document's, or the window's title bar. Throws <c>ACTION_FAILED</c> once the screen has closed, and <c>APP_NOT_OPEN</c> for the first screen while no app page is open.</summary>
    public Task<string> TitleAsync(CancellationToken cancellationToken = default) =>
        UnrecordedAsync(() => ReadTitleAsync(cancellationToken));

    private async Task<string> ReadTitleAsync(CancellationToken cancellationToken)
    {
        var listed = await Windows.ListAsync(Operation(cancellationToken)).ConfigureAwait(false);
        var found = listed.FirstOrDefault(each => _id == OperationContext.FirstScreen ? each.First : each.Id == _id);
        return found?.Title
            ?? throw (
                _id == OperationContext.FirstScreen && listed.Count == 0
                    ? new TestException("APP_NOT_OPEN", "no app page is open; call app.open() or context.goto() first")
                    : new TestException("ACTION_FAILED", "the screen has closed; context.screens() lists the open ones")
            );
    }

    /// <summary>Whether the screen has closed.</summary>
    public Task<bool> IsClosedAsync(CancellationToken cancellationToken = default) =>
        UnrecordedAsync(async () => await FindAsync(cancellationToken).ConfigureAwait(false) is null);

    /// <summary>Whether this is the active screen, the one an engine fixture and the agent act on. <see langword="false"/> once it has closed.</summary>
    public Task<bool> IsActiveAsync(CancellationToken cancellationToken = default) =>
        UnrecordedAsync(async () => (await FindAsync(cancellationToken).ConfigureAwait(false))?.Active == true);

    /// <summary>
    /// Makes this the active screen, the one an engine fixture and the agent act on. Whether it also comes to the front is the engine's: Electron brings
    /// it there.
    /// </summary>
    public Task ActivateAsync(CancellationToken cancellationToken = default) =>
        RunStepAsync(StepKind.Screen, "screen.activate", "", () =>
            Windows.ActivateAsync(_id, Operation(cancellationToken))
        );

    /// <summary>Closes the screen. Idempotent: a screen that has closed stays as it is.</summary>
    public Task CloseAsync(CancellationToken cancellationToken = default) =>
        RunStepAsync(StepKind.Screen, "screen.close", "", async () =>
        {
            // Engines refuse an id that names no open screen, and closing is idempotent everywhere else: a closed screen is already what was asked for.
            if (await FindAsync(cancellationToken).ConfigureAwait(false) is null)
            {
                return;
            }

            try
            {
                await Windows.CloseAsync(_id, Operation(cancellationToken)).ConfigureAwait(false);
            }
            catch (Exception) when (!cancellationToken.IsCancellationRequested)
            {
                // It closed between the listing and the call, by itself or through a second close().
                if (await FindAsync(cancellationToken).ConfigureAwait(false) is not null)
                {
                    throw;
                }
            }
        });
}

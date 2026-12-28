// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Internal;

namespace E2E;

/// <summary>
/// One isolated client of the app: a browser context, an app process, a device. Its <see cref="App"/>, <see cref="Screen"/>, and <see cref="Agent"/> are the
/// built-in ones, which a test's own <c>App</c>, <c>Screen</c>, and <c>Agent</c> are too. Upstream's <c>Context</c> (<c>types.ts</c>), the <c>context</c> fixture
/// (<c>run/context.ts</c>).
/// </summary>
public class Context : IAsyncDisposable
{
    private readonly Func<Agent> _agent;
    private readonly EngineMembers? _members;
    private ContextStorage? _storage;
    private Secrets? _secrets;

    /// <summary>
    /// Makes the context an engine's <see cref="EngineMembersSpec.ContextFactory"/> builds, over what the harness made for the attempt. .NET-only:
    /// upstream's engine adds its members to the core context with <c>extend</c>, which a C# object cannot take at run time.
    /// </summary>
    protected Context(ContextInit init)
        : this(
            (init ?? throw new ArgumentNullException(nameof(init))).Name,
            init.Target,
            init.App,
            init.Screen,
            init.AgentSource,
            init.Members
        ) { }

    internal Context(
        string name,
        string target,
        App app,
        Screen screen,
        Func<Agent> agent,
        EngineMembers? members = null
    )
    {
        _members = members;
        Name = name;
        Target = target;
        App = app;
        Screen = screen;
        _agent = agent;
    }

    /// <summary><c>default</c> for the test's own context.</summary>
    public string Name { get; }

    /// <summary>The name of the config target the context runs on.</summary>
    public string Target { get; }

    /// <summary>
    /// The platform of the target the context runs on: <c>web</c>, <c>ios</c>, <c>android</c>, <c>electron</c>, <c>macos</c>, <c>windows</c>. Upstream's
    /// <c>context.platform</c>. Upstream's types narrow <c>context</c> by it; C# narrows by type, a <see cref="WebContext"/> on <c>web</c>.
    /// </summary>
    public string Platform { get; private set; } = "";

    internal Context WithPlatform(string platform)
    {
        Platform = platform;
        return this;
    }

    /// <summary>
    /// Facts about what the context runs on, none of them the platform: a <see cref="WebMetadata"/> on the web. <see langword="null"/> where the
    /// context's type declares none. Upstream's <c>context.metadata</c>.
    /// </summary>
    public virtual object? Metadata => ExtensionMetadata?.Invoke();

    /// <summary>What the engine's <see cref="EngineExtension.Metadata"/> reads, on each access: where the context's type declares no metadata of its own, <see cref="Metadata"/> is it.</summary>
    internal Func<object?>? ExtensionMetadata { get; set; }

    /// <summary>App lifecycle of this context.</summary>
    public App App { get; }

    /// <summary>Agent steps on this context. Read on first use: acquiring an agent checks its model, which a test that never names one must not pay for.</summary>
    public Agent Agent => _agent();

    /// <summary>The first screen of this context, for the whole test.</summary>
    public Screen Screen { get; }

    /// <summary>
    /// The context's persisted storage: cookies and local storage on a browser, app data on a device. <see cref="ContextStorage.SetAsync"/> and
    /// <see cref="ContextStorage.ClearAsync"/> close the app and leave it closed: open it again with <c>App.OpenAsync()</c>. Upstream's
    /// <c>context.storage</c> (<c>types/context.ts</c>), which a test's own context carries as well as a launched one.
    /// </summary>
    public ContextStorage Storage =>
        _storage
        ?? throw new ConfigurationException(
            "UNSUPPORTED_CAPABILITY",
            "context.storage is not available on this context"
        );

    /// <summary>
    /// The secrets <see cref="PrepareOptions.Secrets"/> and <see cref="PrepareOptions.SecretProviders"/> gave <c>launch()</c>, by name, for
    /// <c>Locator.FillAsync</c> and the agent. A name <c>launch()</c> lacks fails with
    /// <c>SECRET_UNAVAILABLE</c>, naming <c>launch({ secrets })</c>. Upstream's global <c>secrets.get</c>, which finds the launch's secrets
    /// itself. .NET-only: tests run side by side in one process, so a launched context holds its own. Only a context <c>launch()</c> opened has
    /// them; a test's own context reads <see cref="E2E.Secrets.Current"/>.
    /// </summary>
    public Secrets Secrets =>
        _secrets
        ?? throw new ConfigurationException(
            "UNSUPPORTED_CAPABILITY",
            "context.Secrets exists only on a context launch() opened: a test reads Secrets.Current"
        );

    /// <summary>Sets the secrets of a context <c>launch()</c> opened.</summary>
    internal void SetSecrets(IReadOnlyDictionary<string, Secret> values) =>
        _secrets = new Secrets(values, new Dictionary<string, ResolvedCredential>(StringComparer.Ordinal));

    /// <summary>Sets the storage of the context, which the harness builds over its session when it opens.</summary>
    internal void SetStorage(ContextStorage storage) => _storage = storage;

    /// <summary>
    /// The fixtures a typed <c>launch&lt;TFixtures&gt;</c> built for this context, read by <see cref="Members{T}"/> ahead of the engine's
    /// declared members. .NET-only: upstream types the launched context by its engine (<c>Context&lt;Engine&gt;</c>), which C# cannot spell.
    /// </summary>
    internal object? FixturesSlot { get; set; }

    /// <summary>
    /// What the engine adds to the <c>context</c> (<see cref="EngineMembersSpec.Context"/>), as <typeparamref name="T"/>, the type it declares: the web
    /// engine's <c>goto</c> and <c>url</c> of the tab shown, an app's own <c>newPage</c>. Built on first read and kept. Throws <c>UNSUPPORTED_CAPABILITY</c>
    /// when the engine adds none. Upstream's <c>addMembers</c> copies them onto the context; a C# object takes no members at run time.
    /// </summary>
    public T Members<T>()
        where T : class =>
        FixturesSlot is T fixtures
            ? fixtures
            : (_members ?? EngineMembers.None("the context")).Get<T>("context.Members");

    /// <summary>The name of a test's own context, which no context <c>context.create()</c> makes may take. Upstream's <c>DEFAULT_CONTEXT</c>.</summary>
    internal const string DefaultName = "default";

    /// <summary>What owns this context's agent and its end (upstream's <c>ContextOwner</c>); null where nothing does, so <see cref="CreateAsync"/> refuses.</summary>
    internal ContextOwner? Owner { get; set; }

    /// <summary>
    /// Makes another context of the test's target, on a fresh handle of its engine: its steps are in the test's record under its name, its video is among the
    /// test's artifacts, and it closes with the test or through its own <see cref="CloseAsync"/>. Called on a made context, it makes a sibling of the test's own.
    /// With <see cref="ContextOptions.Session"/> it starts from a saved session the test lists (<see cref="E2ESessionsAttribute"/>); with
    /// <see cref="ContextOptions.Storage"/> from those bytes, restored when it opens, and <see cref="ContextOptions.Signal"/> cancels its opening and
    /// every operation on it. Rejects with
    /// <c>UNSUPPORTED_CAPABILITY</c> where nothing would own the context, such as an engine that hosts one context. Upstream's <c>context.create()</c>.
    /// </summary>
    /// <param name="options">The context's <see cref="ContextOptions.Name"/>, and the saved <see cref="ContextOptions.Session"/> or <see cref="ContextOptions.Storage"/> it starts from, and the <see cref="ContextOptions.Signal"/> that cancels it.</param>
    public Task<Context> CreateAsync(ContextOptions options) =>
        Owner is { } owner
            ? owner.Contexts.CreateAsync(options)
            : Task.FromException<Context>(
                new ConfigurationException(
                    "UNSUPPORTED_CAPABILITY",
                    "context.create() makes a context of a test that `e2e run` runs, which closes it with the test: nothing here would own one"
                )
            );

    /// <summary>
    /// Closes a context <see cref="CreateAsync"/> made, and cancels the calls still running on it. Idempotent. On a context
    /// <c>launch()</c> opened it closes only that context; the worker ends with the last one open. The test's own context closes
    /// with the test, and throws here. Upstream's <c>context.close()</c>.
    /// </summary>
    public Task CloseAsync() =>
        Owner?.Close is { } close
            ? close()
            : Task.FromException(
                new TestException(
                    "INVALID_ARGUMENT",
                    "context.close() closes a context that context.create() made: the test's own context closes with the test"
                )
            );

    /// <summary>Closes the context, as <see cref="CloseAsync"/> does; on a test's own context it does nothing, as it closes with the test. Upstream's <c>[Symbol.asyncDispose]</c>.</summary>
    public virtual async ValueTask DisposeAsync()
    {
        if (Owner?.Close is { } close)
        {
            await close().ConfigureAwait(false);
        }
    }
}

/// <summary>What <see cref="Context.CreateAsync"/> takes. Upstream's <c>ContextOptions</c> (<c>types.ts</c>).</summary>
public sealed record ContextOptions
{
    /// <summary>
    /// What scopes the context's replay recordings, and what a context a test makes is called in the test's report: 1 through 64 ASCII letters, numbers,
    /// <c>_</c>, <c>-</c>, or <c>.</c>; never <c>default</c> or <c>video</c>, in any letter case. On a <c>launch()</c> context, left out, the context shares
    /// the first context's recordings. In a test, left out, the context is called <c>context-1</c>, <c>context-2</c>, and so on, skipping names the test already used;
    /// a name is unique among the test's open contexts by more than case. A context that fails to open frees its name, unless its session had already
    /// opened: then the name stays taken for the rest of the test.
    /// </summary>
    public string? Name { get; init; }

    /// <summary>
    /// The configured target the context opens on (upstream's <c>launch()</c> <c>target</c> option): left out, the test's own target.
    /// </summary>
    public string? Target { get; init; }

    /// <summary>The name of a saved session the context starts from: one a setup test saves, and the test lists in its sessions.</summary>
    public string? Session { get; init; }

    /// <summary>
    /// Storage the context starts from, restored into it when it opens: the bytes a capture returned, as a <see cref="Blob"/>.
    /// The bytes hold credentials in plaintext: keep them out of logs and version control. Never with <see cref="Session"/>.
    /// Upstream's <c>storage</c>, whose <c>Blob</c> the port's <see cref="Blob"/> stands for.
    /// </summary>
    public Blob? Storage { get; init; }

    /// <summary>Cancels opening the context and every operation on it. Upstream's <c>signal</c>, whose <c>AbortSignal</c> a <see cref="CancellationToken"/> stands for.</summary>
    public CancellationToken? Signal { get; init; }

    /// <summary>
    /// Engine-specific settings for this client alone, as upstream's <c>overrides</c>: on a device target,
    /// <c>MobileLaunchOptions.Device</c> selects one local device for it. Null uses the engine defaults.
    /// </summary>
    public object? Overrides { get; init; }
}

/// <summary>What owns the <see cref="Context"/> of an attempt: the contexts <see cref="Context.CreateAsync"/> makes beside it, and for a made context its end. Upstream's <c>ContextOwner</c> (<c>run/fixtures.ts</c>).</summary>
internal sealed class ContextOwner
{
    /// <summary>The test's own context: <paramref name="contexts"/> makes its siblings, and it closes with the test.</summary>
    public ContextOwner(IContextMaker contexts) => Contexts = contexts;

    /// <summary>A context <see cref="Context.CreateAsync"/> made, with the name and the key its files are named after, and what closes it. A <c>launch()</c> context passes neither name nor a made key, only what closes it.</summary>
    public ContextOwner(IContextMaker contexts, string? name, string? key, Func<Task> close)
        : this(contexts)
    {
        Name = name;
        Key = key;
        Close = close;
    }

    /// <summary>
    /// A context <c>Launch.LaunchAsync</c> returned or one its <see cref="Context.CreateAsync"/> made: <paramref name="close"/> closes it (the last
    /// open context's close also ends the engine). Upstream's <c>{ kind: 'launched' }</c> owner (<c>run/fixtures.ts</c>).
    /// </summary>
    public ContextOwner(IContextMaker contexts, Func<Task> close, bool launched)
        : this(contexts)
    {
        Close = close;
        Launched = launched;
    }

    public IContextMaker Contexts { get; }

    /// <summary>Whether the context is a launched one. Upstream's <c>isLaunchedContext</c> (<c>run/context.ts</c>) reads it.</summary>
    public bool Launched { get; init; }

    /// <summary>Whether <paramref name="context"/> is the <c>context</c> of an attempt a launched owner holds. Upstream's <c>isLaunchedContext</c> (<c>run/context.ts</c>).</summary>
    public static bool IsLaunchedContext(Context? context) => context?.Owner is { Launched: true };

    /// <summary>The made context's name; null for the test's own.</summary>
    public string? Name { get; }

    /// <summary>What a made context's files are named after; null for the test's own.</summary>
    public string? Key { get; }

    /// <summary>Closes a made context; null for the test's own, which closes with the test.</summary>
    public Func<Task>? Close { get; }
}

/// <summary>What makes the contexts of one test beside its own, for <see cref="Context.CreateAsync"/>. Upstream's <c>ContextMaker</c> (<c>run/context.ts</c>).</summary>
internal interface IContextMaker
{
    Task<Context> CreateAsync(ContextOptions options);
}

/// <summary>
/// What the harness made for one context, handed to an engine's <see cref="EngineMembersSpec.ContextFactory"/> to build the context a test reads. .NET-only:
/// upstream's engine adds members to the core context with <c>extend</c>.
/// </summary>
public sealed class ContextInit
{
    internal ContextInit(
        string name,
        string target,
        App app,
        Screen screen,
        Func<Agent> agent,
        EngineMembers? members,
        LocatorEngine? engine = null,
        Func<Screen, EngineScreen, EngineMembers?>? screenMembers = null
    )
    {
        Engine = engine;
        ScreenMembers = screenMembers;
        Name = name;
        Target = target;
        App = app;
        Screen = screen;
        AgentSource = agent;
        Members = members;
    }

    /// <summary>The context's name, <c>default</c> for the test's own.</summary>
    public string Name { get; }

    /// <summary>The name of the config target the context runs on.</summary>
    public string Target { get; }

    /// <summary>The context's app.</summary>
    public App App { get; }

    /// <summary>The context's screen.</summary>
    public Screen Screen { get; }

    internal Func<Agent> AgentSource { get; }

    internal EngineMembers? Members { get; }

    /// <summary>The engine of a context with screens, for a <see cref="WindowContext"/>; null for a context with one screen.</summary>
    internal LocatorEngine? Engine { get; }

    internal Func<Screen, EngineScreen, EngineMembers?>? ScreenMembers { get; }
}

/// <summary>Picks screens by what a user sees of them. Upstream's <c>ScreenMatcher</c>.</summary>
public sealed class ScreenMatcher
{
    /// <summary>A string matches the whole title; a <see cref="Regex"/> tests it.</summary>
    public TextMatch? Title { get; init; }

    /// <summary>A string matches the whole URL; a <see cref="Regex"/> tests it. A screen with no URL, as a desktop window, matches none.</summary>
    public TextMatch? Url { get; init; }

    internal bool Names => Title is not null || Url is not null;

    internal bool Matches(EngineScreen screen) => Matches(screen.Title, Title) && Matches(screen.Location, Url);

    private static bool Matches(string? text, TextMatch? wanted)
    {
        if (wanted is null)
        {
            return true;
        }

        // A screen with no URL, as a desktop window, matches none.
        if (text is null)
        {
            return false;
        }

        return wanted.Pattern is { } pattern ? pattern.IsMatch(text) : text == wanted.Text;
    }

    internal string Describe()
    {
        var parts = new List<string>();
        if (Title is not null)
        {
            parts.Add("title " + Title);
        }

        if (Url is not null)
        {
            parts.Add("url " + Url);
        }

        return string.Join(" and ", parts);
    }
}

/// <summary>
/// The context of an engine with more than one screen: the web, Electron, and the desktop. Upstream's <c>WindowContext</c>.
/// </summary>
public class WindowContext : Context
{
    /// <summary>A title as <c>JSON.stringify</c> writes it: only a quote, a backslash, and a control character escaped.</summary>
    private static readonly System.Text.Json.JsonSerializerOptions TitleLiteral = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly LocatorEngine _engine;
    private readonly Func<WindowScreen, EngineScreen, EngineMembers?>? _screenMembers;
    private readonly WindowScreen _first;
    private readonly Dictionary<string, WindowScreen> _held = new(StringComparer.Ordinal);

    /// <summary>
    /// Makes the window context an engine's <see cref="EngineMembersSpec.ContextFactory"/> builds, over what the harness made for the attempt. .NET-only,
    /// as <see cref="Context(ContextInit)"/> is.
    /// </summary>
    protected WindowContext(ContextInit init)
        : this(
            (init ?? throw new ArgumentNullException(nameof(init))).Name,
            init.Target,
            init.App,
            (WindowScreen)init.Screen,
            init.Engine ?? throw new ArgumentException("a window context needs the engine's screens", nameof(init)),
            init.AgentSource,
            init.Members,
            init.ScreenMembers
        ) { }

    internal WindowContext(
        string name,
        string target,
        App app,
        WindowScreen screen,
        LocatorEngine engine,
        Func<Agent> agent,
        EngineMembers? members = null,
        Func<Screen, EngineScreen, EngineMembers?>? screenMembers = null
    )
        : base(name, target, app, screen, agent, members)
    {
        _screenMembers = screenMembers;
        _engine = engine;
        _first = screen;
    }

    /// <summary>The first screen of this context, for the whole test.</summary>
    public new WindowScreen Screen => _first;

    private ISessionWindows Windows => _engine.Windows!;

    /// <summary>One object per screen for the whole attempt, the first tab's included, so a test can compare the screens two calls gave. Upstream's <c>screenOf</c>.</summary>
    private WindowScreen ScreenOf(EngineScreen listed)
    {
        lock (_held)
        {
            if (!_held.TryGetValue(listed.Id, out var screen))
            {
                screen = new WindowScreen(_first, _engine.OnScreen(listed.Id), listed.Id);
                screen.EngineMembers = _screenMembers?.Invoke(screen, listed);
                _held[listed.Id] = screen;
            }

            return screen;
        }
    }

    private OperationContext Operation(CancellationToken cancellationToken) =>
        _engine.OperationWithin(_engine.DeadlineFor()).WithSignal(_engine.Token(cancellationToken));

    /// <summary>
    /// The open screens: <see cref="Screen"/> first while it is open, then the others in the order they opened; with <paramref name="match"/>, only the
    /// ones it picks.
    /// </summary>
    public Task<IReadOnlyList<WindowScreen>> ScreensAsync(
        ScreenMatcher? match = null,
        CancellationToken cancellationToken = default
    ) =>
        _engine.Steps is { } steps
            ? steps.UnrecordedAsync(() => ReadScreensAsync(match, cancellationToken))
            : ReadScreensAsync(match, cancellationToken);

    private async Task<IReadOnlyList<WindowScreen>> ReadScreensAsync(
        ScreenMatcher? match,
        CancellationToken cancellationToken
    )
    {
        var listed = await Windows.ListAsync(Operation(cancellationToken)).ConfigureAwait(false);
        return [.. listed.Where(each => match is null || match.Matches(each)).Select(ScreenOf)];
    }

    /// <summary>
    /// Runs <paramref name="trigger"/> and resolves with the screen it opened: a popup, a new window. The new screen does not become the active one, and
    /// <see cref="Screen"/> stays the first. Throws <c>ACTION_FAILED</c> when none opens in time. <see cref="ActionOptions.Timeout"/> runs from the call and
    /// never cuts <paramref name="trigger"/> short, whose calls keep their own timeouts: once <paramref name="trigger"/> returns, the screen is looked for at
    /// least once, and waited for only for what is left.
    /// </summary>
    public Task<WindowScreen> WaitForScreenAsync(
        Func<Task> trigger,
        ActionOptions? options = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(trigger);
        CheckOptions(options);
        return WaitAsync(trigger, null, options, cancellationToken);
    }

    /// <summary>
    /// Resolves with the first open screen <paramref name="match"/> picks, waiting for one to open: for a screen the app opens on its own. It does not become
    /// the active one. Throws <c>ACTION_FAILED</c> when none is open in time.
    /// </summary>
    public Task<WindowScreen> WaitForScreenAsync(
        ScreenMatcher match,
        ActionOptions? options = null,
        CancellationToken cancellationToken = default
    )
    {
        if (match is null || !match.Names)
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                match is null
                    ? "context.waitForScreen() takes the function that opens the screen, or { title, url } for one the app opens on its own"
                    : "context.waitForScreen() takes a title or a url to wait for"
            );
        }

        CheckOptions(options);
        return WaitAsync(null, match, options, cancellationToken);
    }

    /// <summary>
    /// Opens a screen, blank or at <paramref name="url"/> (as <c>screen.navigate</c> resolves it), which becomes neither the active one nor the first. A screen
    /// that fails to open at <paramref name="url"/> is closed before the error is thrown. Throws <c>APP_NOT_OPEN</c> before <c>App.OpenAsync</c> and after the app closed, and <c>UNSUPPORTED_CAPABILITY</c> where only the app opens screens
    /// (<see cref="CanOpenScreens"/> says where that is). Upstream's <c>newScreen(url?)</c> exists only where the engine opens screens; C# has no optional member.
    /// </summary>
    public async Task<WindowScreen> NewScreenAsync(string? url = null, CancellationToken cancellationToken = default)
    {
        if (!Windows.Opens)
        {
            throw new TestException(
                "UNSUPPORTED_CAPABILITY",
                "context.newScreen() is not available on this target: its engine does not open screens, only the app does"
            );
        }

        var opened = await _first
            .RunStepAsync(StepKind.Screen, "context.newScreen", "", async () =>
                ScreenOf(
                    await AppNotOpen
                        .GuardAsync(() => Windows.OpenAsync(Operation(cancellationToken)))
                        .ConfigureAwait(false)
                )
            )
            .ConfigureAwait(false);
        if (url is null)
        {
            return opened;
        }

        try
        {
            await App.NavigateAsync(opened.Id, url, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception navigation)
        {
            // A screen the caller never got back is closed here, or it stays open with nothing to close it.
            try
            {
                await opened.CloseAsync(CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception closing)
            {
                // The navigation's own failure is the one to report; the close failure rides along on it.
                navigation.Data["context.newScreen.closeFailure"] = closing.Message;
            }

            throw;
        }

        return opened;
    }

    /// <summary>Whether the engine opens a blank screen on request, which <see cref="NewScreenAsync"/> needs. .NET-only: see <see cref="NewScreenAsync"/>.</summary>
    public bool CanOpenScreens => Windows.Opens;

    private static void CheckOptions(ActionOptions? options)
    {
        if (options is not null)
        {
            Time.CheckStepTimeout(options.Timeout, "context.waitForScreen option");
        }
    }

    private Task<WindowScreen> WaitAsync(
        Func<Task>? trigger,
        ScreenMatcher? match,
        ActionOptions? options,
        CancellationToken cancellationToken
    ) => _first.RunStepAsync(StepKind.Screen, "context.waitForScreen", "", async () =>
        {
            var token = _engine.Token(cancellationToken);
            var deadline = _engine.DeadlineFor(options?.Timeout);
            Func<EngineScreen, bool> wanted;
            if (trigger is not null)
            {
                var before = (
                    await Windows.ListAsync(_engine.OperationWithin(deadline).WithSignal(token)).ConfigureAwait(false)
                )
                    .Select(each => each.Id)
                    .ToHashSet(StringComparer.Ordinal);
                await trigger().ConfigureAwait(false);
                wanted = each => !before.Contains(each.Id);
            }
            else
            {
                wanted = match!.Matches;
            }

            IReadOnlyList<EngineScreen> last = [];
            while (true)
            {
                Exception? cut = null;
                IReadOnlyList<EngineScreen>? listed = null;
                try
                {
                    listed = await Windows
                        .ListAsync(_engine.OperationWithin(deadline).WithSignal(token))
                        .ConfigureAwait(false);
                }
                catch (Exception error)
                    when (error is not OperationCanceledException
                        && !token.IsCancellationRequested
                        && (
                            error is EngineException { Retryable: true }
                            || deadline.Remaining(_engine.Clock.GetUtcNow()) <= TimeSpan.Zero
                        )
                    )
                {
                    // A listing that could not be read yet is this call still waiting, and at the deadline its cause: not a failure of its own.
                    cut = error;
                }

                var found = listed?.FirstOrDefault(wanted);
                if (found is not null)
                {
                    return ScreenOf(found);
                }

                last = listed ?? last;
                var remaining = deadline.Remaining(_engine.Clock.GetUtcNow());
                if (remaining <= TimeSpan.Zero)
                {
                    var message = match is null
                        ? "context.waitForScreen: no new screen was open in time; the trigger must open a tab or a window, and one that closes itself right after it opens is missed"
                        : $"context.waitForScreen: no screen with {match.Describe()} was open in time; open: {(last.Count == 0 ? "none" : string.Join(", ", last.Select(each => System.Text.Json.JsonSerializer.Serialize(each.Title, TitleLiteral))))}";
                    throw cut is null
                        ? new TestException("ACTION_FAILED", message)
                        : new TestException("ACTION_FAILED", message, cut);
                }

                await Time.Sleep(
                        remaining < _engine.PollInterval ? remaining : _engine.PollInterval,
                        _engine.Clock,
                        token
                    )
                    .ConfigureAwait(false);
            }
        });
}

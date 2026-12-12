// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Electron;

/// <summary>
/// What <see cref="ElectronContext.Metadata"/> names about the app an Electron context runs: the versions the app's last launch reported, else the
/// installed binary's. Upstream's <c>ElectronMetadata</c> (<c>electron/fixtures.ts</c>).
/// </summary>
public sealed class ElectronMetadata
{
    private readonly Func<IReadOnlyDictionary<string, string>> _info;

    internal ElectronMetadata(Func<IReadOnlyDictionary<string, string>> info) => _info = info;

    /// <summary>The Electron version, such as <c>39.2.0</c>; <see langword="null"/> when it is not known yet.</summary>
    public string? Version => Fact("electron");

    /// <summary>The Chromium version the app runs; <see langword="null"/> before the app first launched.</summary>
    public string? Chromium => Fact("chromium");

    private string? Fact(string name) => _info().TryGetValue(name, out var value) && value.Length > 0 ? value : null;
}

/// <summary>
/// The context of an Electron target: the app, each of its windows as a screen, and what the app does, flat on it: <c>context.LaunchAsync()</c>,
/// <c>context.EvaluateAsync()</c>, <c>context.Expect</c>. The window calls are left out, since <see cref="WindowContext.ScreensAsync"/> and
/// <c>WaitForScreenAsync</c> replace them, and so is <c>Locator</c>: <c>screen.Locator()</c> queries one window. Each call is a
/// <c>context.&lt;method&gt;</c> step. Upstream's <c>ElectronContext</c> (<c>electron/fixtures.ts</c>). The <see cref="Electron"/> fixture is the deprecated
/// alias of the members here: the same object.
/// </summary>
public sealed class ElectronContext : WindowContext
{
    internal ElectronContext(ContextInit init)
        : base(init) { }

    /// <summary>The engine's <see cref="EngineMembersSpec.ContextFactory"/>: what the harness builds an Electron target's context with.</summary>
    internal static Context Create(ContextInit init) => new ElectronContext(init);

    /// <summary>The versions of the app: its last launch's, else the installed binary's. Read on each access.</summary>
    public override ElectronMetadata Metadata => new(Electron.Surface.Info);

    /// <summary>The deprecated alias of this context's members: the same calls, kept for tests written before the members moved onto the context.</summary>
    public Electron Electron => Members<Electron>();

    /// <inheritdoc cref="E2E.Electron.Electron.Expect"/>
    public IElectronExpectation Expect => Electron.Expect;

    /// <inheritdoc cref="E2E.Electron.Electron.UserDataDir"/>
    public string UserDataDir => Electron.UserDataDir;

    /// <inheritdoc cref="E2E.Electron.Electron.Keyboard"/>
    public ElectronKeyboard Keyboard => Electron.Keyboard;

    /// <inheritdoc cref="E2E.Electron.Electron.Mouse"/>
    public ElectronMouse Mouse => Electron.Mouse;

    /// <inheritdoc cref="E2E.Electron.Electron.Menu"/>
    public ElectronMenu Menu => Electron.Menu;

    /// <inheritdoc cref="E2E.Electron.Electron.LaunchAsync"/>
    public Task LaunchAsync(ElectronLaunchOptions? options = null, CancellationToken cancellationToken = default) =>
        Electron.LaunchAsync(options, cancellationToken);

    /// <inheritdoc cref="E2E.Electron.Electron.WaitForUrlAsync"/>
    public Task WaitForUrlAsync(
        TextMatch url,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    ) => Electron.WaitForUrlAsync(url, timeout, cancellationToken);

    /// <inheritdoc cref="E2E.Electron.Electron.EvaluateAsync"/>
    public Task<object?> EvaluateAsync(string fn, object? arg = null, CancellationToken cancellationToken = default) =>
        Electron.EvaluateAsync(fn, arg, cancellationToken);

    /// <inheritdoc cref="E2E.Electron.Electron.WaitForDownloadAsync"/>
    public Task<ElectronDownload> WaitForDownloadAsync(
        Func<Task> trigger,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    ) => Electron.WaitForDownloadAsync(trigger, timeout, cancellationToken);

    /// <inheritdoc cref="E2E.Electron.Electron.OnDialogAsync"/>
    public Task<Func<Task>> OnDialogAsync(DialogHandler handler, CancellationToken cancellationToken = default) =>
        Electron.OnDialogAsync(handler, cancellationToken);
}

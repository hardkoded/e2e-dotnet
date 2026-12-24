// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Electron;

/// <summary>
/// What <c>context.Metadata</c> names about the app an Electron context runs: the versions the app's last launch reported, else the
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
/// What an Electron target adds to its <c>context</c>, read with <c>context.Members&lt;ElectronContextMembers&gt;()</c>: the app and what the app does,
/// <c>EvaluateAsync()</c>, <c>Expect</c>. The window calls are left out, since the core context's <c>ScreensAsync</c> and <c>WaitForScreenAsync</c>
/// replace them, and so is <c>Locator</c>: <c>screen.Locator()</c> queries one window. Each call is a <c>context.&lt;method&gt;</c> step. Upstream's
/// <c>ElectronContextMembers</c> (<c>electron/fixtures.ts</c>); upstream copies these onto <c>context</c>, which a C# object cannot take at run time.
/// </summary>
public sealed class ElectronContextMembers
{
    internal ElectronContextMembers(Electron electron) => Electron = electron;

    internal Electron Electron { get; }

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

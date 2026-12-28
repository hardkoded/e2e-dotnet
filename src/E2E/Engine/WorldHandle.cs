// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using Microsoft.Playwright;

namespace E2E.Engine;

/// <summary>
/// A JavaScript object held by the main-world listener of <see cref="MainWorldChannel"/> on a page whose built-ins broke
/// Playwright's own evaluation (Firefox and WebKit). Playwright has no handle into such a page's main world, so this implements
/// <see cref="IJSHandle"/> over the channel; an element the listener answers is resolved to a real Playwright element handle
/// instead. .NET-only.
/// </summary>
internal sealed class WorldHandle(MainWorldChannel channel, IFrame frame, string key) : IJSHandle
{
    private int _disposed;

    public MainWorldChannel Channel { get; } = channel;

    public IFrame Frame { get; } = frame;

    public string Key { get; } = key;

    public bool IsDisposed => Volatile.Read(ref _disposed) != 0;

    public IElementHandle? AsElement() => null;

    public async Task<T> EvaluateAsync<T>(string expression, object? arg = null)
    {
        var text = await EvaluateTextAsync(expression, arg).ConfigureAwait(false);
        return PageWorld.ParseText<T>(text);
    }

    public async Task<JsonElement?> EvaluateAsync(string expression, object? arg = null)
    {
        var text = await EvaluateTextAsync(expression, arg).ConfigureAwait(false);
        return PageWorld.ParseText<JsonElement?>(text);
    }

    public async Task<IJSHandle> EvaluateHandleAsync(string expression, object? arg = null)
    {
        ThrowIfDisposed();
        return await Channel
            .HandleHandleAsync(this, OwnBuiltins.WithKeptBuiltins(expression), arg)
            .ConfigureAwait(false);
    }

    public async Task<Dictionary<string, IJSHandle>> GetPropertiesAsync()
    {
        ThrowIfDisposed();
        var text = await Channel
            .HandleTextAsync(
                this,
                OwnBuiltins.WithKeptBuiltins(PageWorld.AsText("(subject) => Object.keys(subject)")),
                null
            )
            .ConfigureAwait(false);
        var names = PageWorld.ParseText<string[]>(text) ?? [];
        var properties = new Dictionary<string, IJSHandle>(names.Length, StringComparer.Ordinal);
        foreach (var name in names)
        {
            properties[name] = await GetPropertyAsync(name).ConfigureAwait(false);
        }

        return properties;
    }

    public async Task<IJSHandle> GetPropertyAsync(string propertyName)
    {
        ThrowIfDisposed();
        return await Channel
            .HandleHandleAsync(this, OwnBuiltins.WithKeptBuiltins("(subject, name) => subject[name]"), propertyName)
            .ConfigureAwait(false);
    }

    public async Task<JsonElement?> JsonValueAsync()
    {
        var text = await JsonTextAsync().ConfigureAwait(false);
        return PageWorld.ParseText<JsonElement?>(text);
    }

    public async Task<T> JsonValueAsync<T>()
    {
        var text = await JsonTextAsync().ConfigureAwait(false);
        return PageWorld.ParseText<T>(text);
    }

    public ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            _ = ReleaseAsync();
        }

        return ValueTask.CompletedTask;
    }

    private Task<string?> EvaluateTextAsync(string expression, object? arg)
    {
        ThrowIfDisposed();
        return Channel.HandleTextAsync(this, OwnBuiltins.WithKeptBuiltins(PageWorld.AsText(expression)), arg);
    }

    private async Task<string?> JsonTextAsync()
    {
        ThrowIfDisposed();
        return await Channel
            .HandleTextAsync(this, OwnBuiltins.WithKeptBuiltins(PageWorld.AsText("(value) => value")), null)
            .ConfigureAwait(false);
    }

    private void ThrowIfDisposed()
    {
        if (IsDisposed)
        {
            throw new PlaywrightException("Error: JSHandle is disposed!");
        }
    }

    [SlopwatchSuppress("SW003", "Best-effort release; the page or its document may already be gone")]
    private async Task ReleaseAsync()
    {
        try
        {
            await Channel.ReleaseAsync(this).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The page or its document went away, and the registry with it.
        }
    }
}

// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using WebDriverBiDi;
using WebDriverBiDi.BrowsingContext;

namespace E2E.Bidi.Tests.PageLib;

/// <summary>One <c>script.callFunction</c> the library sent: its declaration, <c>this</c>, arguments, and target.</summary>
internal sealed record LibraryCommand(string Declaration, string? Handle, IReadOnlyList<string> Args, string Context);

/// <summary>
/// The test helper <c>browserWithDocuments</c> of upstream's <c>page-lib.test.ts</c>: a browser whose documents each keep the library a call
/// installs there. <see cref="Navigate"/> replaces a context's document, after which the handle made for the old one answers
/// <c>no such handle</c>, as Chromium and Firefox do. <c>install</c> answers each install; by default a handle to the context's current
/// document.
/// </summary>
internal sealed class BrowserWithDocuments : IAsyncDisposable
{
    private readonly FakeBrowser _browser;
    private readonly Dictionary<string, int> _documents = [];

    private BrowserWithDocuments(Func<string, string>? install, Task? holdInstall, Task? holdCall)
    {
        _browser = FakeBrowser
            .StartAsync(async command =>
            {
                var target = command.Params.GetProperty("target").GetProperty("context").GetString()!;
                string document;
                lock (_documents)
                {
                    document = $"{target}#{_documents.GetValueOrDefault(target)}";
                }

                var handle = command.Params.TryGetProperty("this", out var self)
                    ? self.GetProperty("handle").GetString()
                    : null;
                var args = command.Params.TryGetProperty("arguments", out var arguments)
                    ? arguments.EnumerateArray().Select(argument => argument.GetProperty("value").GetString()!).ToList()
                    : [];
                lock (Commands)
                {
                    Commands.Add(
                        new LibraryCommand(
                            command.Params.GetProperty("functionDeclaration").GetString()!,
                            handle,
                            args,
                            target
                        )
                    );
                }

                if (args.Count == 0)
                {
                    var result = install is null
                        ? $$"""{"type":"object","handle":"library@{{document}}"}"""
                        : install(target);
                    if (holdInstall is not null)
                    {
                        await holdInstall.ConfigureAwait(false);
                    }

                    return FakeAnswer.Success($$"""{"type":"success","realm":"{{document}}","result":{{result}}}""");
                }

                if (handle is not null && handle != $"library@{document}")
                {
                    return FakeAnswer.Error("no such handle", "Handle was not found.");
                }

                if (holdCall is not null)
                {
                    await holdCall.ConfigureAwait(false);
                }

                var value = JsonSerializer.Serialize(JsonSerializer.Serialize(document));
                return FakeAnswer.Success(
                    $$$"""{"type":"success","realm":"{{{document}}}","result":{"type":"string","value":{{{value}}}}}"""
                );
            })
            .GetAwaiter()
            .GetResult();
    }

    /// <summary>The protocol session over the fake browser.</summary>
    public BiDiDriver Driver => _browser.Driver;

    /// <summary>Every command the library sent, in the order the browser got them.</summary>
    public List<LibraryCommand> Commands { get; } = [];

    /// <summary>Starts the browser. <paramref name="install"/> answers each install with the JSON of a remote value.</summary>
    public static BrowserWithDocuments Start(
        Func<string, string>? install = null,
        Task? holdInstall = null,
        Task? holdCall = null
    ) => new(install, holdInstall, holdCall);

    /// <summary>Replaces a context's document.</summary>
    public void Navigate(string context)
    {
        lock (_documents)
        {
            _documents[context] = _documents.GetValueOrDefault(context) + 1;
        }
    }

    /// <summary>The browser starts a navigation in a context, which puts a new document in place; returns once the driver has told its observers.</summary>
    public async Task StartNavigationAsync(string context)
    {
        Navigate(context);
        var told = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = Driver.BrowsingContext.OnNavigationStarted.AddObserver(_ => told.TrySetResult());
        _browser.Emit(
            "browsingContext.navigationStarted",
            $$"""{"context":"{{context}}","navigation":"nav-1","timestamp":0,"url":"http://app/"}"""
        );
        await told.Task.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
    }

    /// <summary>The browser finishes loading a context's document; returns once the driver has told its observers.</summary>
    public async Task LoadAsync(string context)
    {
        var told = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = Driver.BrowsingContext.OnLoad.AddObserver(_ => told.TrySetResult());
        _browser.Emit(
            "browsingContext.load",
            $$"""{"context":"{{context}}","navigation":"nav-1","timestamp":0,"url":"http://app/"}"""
        );
        await told.Task.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
    }

    /// <summary>The browser destroys a context; returns once the driver has told its observers.</summary>
    public async Task DestroyAsync(string context)
    {
        var told = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = Driver.BrowsingContext.OnContextDestroyed.AddObserver(_ => told.TrySetResult());
        _browser.Emit(
            "browsingContext.contextDestroyed",
            $$"""{"context":"{{context}}","children":[],"url":"about:blank","userContext":"default","clientWindow":"w","originalOpener":null,"parent":null}"""
        );
        await told.Task.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync() => _browser.DisposeAsync();
}

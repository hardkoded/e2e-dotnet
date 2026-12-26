// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;
using System.Text.Json;
using Microsoft.Playwright;

namespace E2E.Tests.AttemptSession;

/// <summary>
/// A Playwright interface answered by the members a test sets, by name; any other
/// member throws, but for a subscription to an event (the app log listens to several), which nobody hears. It stands in for the remote browser, as upstream mocks <c>connectCdp</c>.
/// </summary>
public class Fake<T> : DispatchProxy
    where T : class
{
    public Dictionary<string, Func<object?[], object?>> Members { get; } = new(StringComparer.Ordinal);

    public static (T Proxy, Fake<T> Fake) New()
    {
        var proxy = Create<T, Fake<T>>();
        return (proxy, (Fake<T>)(object)proxy);
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        ArgumentNullException.ThrowIfNull(targetMethod);
        if (Members.TryGetValue(targetMethod.Name, out var member))
        {
            return member(args ?? []);
        }

        return
            targetMethod.Name.StartsWith("add_", StringComparison.Ordinal)
            || targetMethod.Name.StartsWith("remove_", StringComparison.Ordinal)
            ? null
            : throw new NotSupportedException(typeof(T).Name + "." + targetMethod.Name);
    }
}

/// <summary>A remote browser whose context identity may arrive after cancellation.</summary>
internal sealed class FakeRemote
{
    private readonly List<EventHandler<IPage>> _appeared = [];
    private bool _connected = true;

    private FakeRemote(string? identity, Task<JsonElement?>? response)
    {
        var (context, contextFake) = Fake<IBrowserContext>.New();
        Context = context;
        ContextFake = contextFake;
        contextFake.Members["get_Pages"] = _ => (IReadOnlyList<IPage>)Pages.ToList();
        contextFake.Members["NewPageAsync"] = _ => Task.FromResult(Pages[^1]);
        contextFake.Members["AddInitScriptAsync"] = _ => Task.FromResult(Registration);
        contextFake.Members["SetOfflineAsync"] = args =>
        {
            lock (OfflineCalls)
            {
                OfflineCalls.Add((bool)args[0]!);
            }

            return Task.CompletedTask;
        };
        var (clock, clockFake) = Fake<IClock>.New();
        foreach (var call in new[] { "InstallAsync", "RunForAsync", "FastForwardAsync", "PauseAtAsync", "ResumeAsync" })
        {
            clockFake.Members[call] = _ => Task.CompletedTask;
        }

        contextFake.Members["get_Clock"] = _ => clock;
        contextFake.Members["add_Page"] = args =>
        {
            _appeared.Add((EventHandler<IPage>)args[0]!);
            return null;
        };

        var (session, sessionFake) = Fake<ICDPSession>.New();
        sessionFake.Members["SendAsync"] = _ =>
        {
            Interlocked.Increment(ref SendCalls);
            return response
                ?? Task.FromResult<JsonElement?>(
                    Json(
                        identity is null
                            ? """{"browserContextIds":[]}"""
                            : $$"""{"browserContextIds":[],"defaultBrowserContextId":"{{identity}}"}"""
                    )
                );
        };
        sessionFake.Members["DetachAsync"] = _ => Task.CompletedTask;

        var (browser, browserFake) = Fake<IBrowser>.New();
        Browser = browser;
        contextFake.Members["get_Browser"] = _ => Browser;
        browserFake.Members["NewBrowserCDPSessionAsync"] = _ => Task.FromResult(session);
        browserFake.Members["get_Contexts"] = _ => (IReadOnlyList<IBrowserContext>)[context];
        browserFake.Members["get_IsConnected"] = _ => _connected;
        browserFake.Members["CloseAsync"] = _ =>
        {
            Interlocked.Increment(ref CloseCalls);
            _connected = false;
            return Task.CompletedTask;
        };
    }

    public IBrowser Browser { get; }

    public IBrowserContext Context { get; }

    public Fake<IBrowserContext> ContextFake { get; }

    public List<IPage> Pages { get; } = [];

    /// <summary>Each value <c>SetOfflineAsync</c> was called with.</summary>
    public List<bool> OfflineCalls { get; } = [];

#pragma warning disable SA1401, CA1051 // Counted with Interlocked from the engine's threads.
    public int SendCalls;

    public int CloseCalls;
#pragma warning restore SA1401, CA1051

    /// <summary>What <c>AddInitScriptAsync</c> hands back: a handle that removes the script.</summary>
    public static IAsyncDisposable Registration { get; } = new NoRegistration();

    public static FakeRemote Create(string? identity = null, Task<JsonElement?>? response = null) =>
        new(identity, response);

    /// <summary>Stands in for the Playwright driver, which a fake remote never talks to.</summary>
    public static Task<IPlaywright> Playwright()
    {
        var (playwright, fake) = Fake<IPlaywright>.New();
        fake.Members["Dispose"] = _ => null;
        var (selectors, selectorsFake) = Fake<ISelectors>.New();
        selectorsFake.Members["RegisterAsync"] = _ => Task.CompletedTask;
        fake.Members["get_Selectors"] = _ => selectors;
        return Task.FromResult(playwright);
    }

    public static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    /// <summary>The app opens a tab of its own.</summary>
    public void Popup(IPage page)
    {
        Pages.Add(page);
        foreach (var listener in _appeared)
        {
            listener(Context, page);
        }
    }

    /// <summary>Drops the transport, as the engine sees it.</summary>
    public void Disconnect() => _connected = false;

    private sealed class NoRegistration : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

/// <summary>A page target whose identity response may outlive its attempt.</summary>
internal sealed class FakeTarget
{
    private FakeTarget(string id, Task<JsonElement?>? response)
    {
        var (page, pageFake) = Fake<IPage>.New();
        Page = page;
        PageFake = pageFake;
        var (session, sessionFake) = Fake<ICDPSession>.New();
        SessionFake = sessionFake;
        sessionFake.Members["SendAsync"] = _ =>
        {
            Interlocked.Increment(ref SendCalls);
            return response
                ?? Task.FromResult<JsonElement?>(FakeRemote.Json($$$"""{"targetInfo":{"targetId":"{{{id}}}"}}"""));
        };
        sessionFake.Members["DetachAsync"] = _ => Task.CompletedTask;
        var (context, contextFake) = Fake<IBrowserContext>.New();
        contextFake.Members["NewCDPSessionAsync"] = _ => Task.FromResult(session);
        pageFake.Members["get_Context"] = _ => context;
        pageFake.Members["get_Frames"] = _ => (IReadOnlyList<IFrame>)[];
        pageFake.Members["SetViewportSizeAsync"] = args =>
        {
            ViewportCalls.Add(((int)args[0]!, (int)args[1]!));
            return Task.CompletedTask;
        };
        pageFake.Members["get_ViewportSize"] = _ => null;
        pageFake.Members["EmulateMediaAsync"] = args =>
        {
            var options = (PageEmulateMediaOptions)args[0]!;
            Emulated.Add((options.ColorScheme, options.ReducedMotion));
            return Task.CompletedTask;
        };
        pageFake.Members["get_IsClosed"] = _ => Closed;
        pageFake.Members["SetDefaultTimeout"] = _ => null;
        pageFake.Members["GotoAsync"] = args =>
        {
            Gotos.Add(((string)args[0]!, ((PageGotoOptions?)args[1])?.Timeout));
            return Task.FromResult<IResponse?>(null);
        };
        pageFake.Members["CloseAsync"] = _ => Task.CompletedTask;
    }

    public IPage Page { get; }

    public Fake<IPage> PageFake { get; }

    public Fake<ICDPSession> SessionFake { get; }

    public bool Closed { get; set; }

    public List<(int Width, int Height)> ViewportCalls { get; } = [];

    /// <summary>The media each <c>EmulateMediaAsync</c> call carried; a feature it left out is null.</summary>
    public List<(ColorScheme? ColorScheme, ReducedMotion? ReducedMotion)> Emulated { get; } = [];

    /// <summary>Each navigation's URL and the Playwright timeout it was given.</summary>
    public List<(string Url, float? Timeout)> Gotos { get; } = [];

#pragma warning disable SA1401, CA1051 // Counted with Interlocked from the engine's threads.
    public int SendCalls;
#pragma warning restore SA1401, CA1051

    public static FakeTarget Create(string id, Task<JsonElement?>? response = null) => new(id, response);
}

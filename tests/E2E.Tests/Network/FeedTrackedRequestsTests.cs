// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;
using System.Runtime.CompilerServices;
using E2E.Engine;
using Microsoft.Playwright;

namespace E2E.Tests.Network;

/// <summary>Upstream's <c>describe('feedTrackedRequests')</c> in <c>web/tests/unit/network.test.ts</c>.</summary>
public sealed class FeedTrackedRequestsTests
{
    [Fact]
    public async Task Lets_a_body_capture_refused_for_its_size_be_collected_while_the_transfer_never_fails()
    {
        var hub = new RequestTrackerHub(new BackgroundHandlers());
        List<TrackedResponseSource> sources = [];
        hub.Register(
            new TrackerSink(
                static (_, _, _) => { },
                (_, source) => sources.Add(source),
                static (_, _, _) => { },
                static () => { }
            )
        );
        EventHandler<IResponse>? responded = null;
        var context = Fake<IBrowserContext>.Of(
            (method, args) =>
            {
                if (method == "add_Response")
                {
                    responded = (EventHandler<IResponse>)args[0]!;
                }

                return null;
            }
        );
        E2E.Engine.Network.FeedTrackedRequests(context, hub, static _ => false);

        WeakReference? body = null;
        var request = Fake<IRequest>.Of(
            (method, _) =>
                method switch
                {
                    "get_Url" => "https://app.test/api/large",
                    "get_Timing" => new RequestTimingResult(),
                    _ => null,
                }
        );
        var response = Fake<IResponse>.Of(
            (method, _) =>
                method switch
                {
                    "get_Request" => request,
                    "get_Url" => "https://app.test/api/large",
                    "get_Status" => 200,
                    "get_StatusText" => "OK",
                    "get_Headers" => new Dictionary<string, string>
                    {
                        ["content-type"] = "application/json",
                        ["content-length"] = "4096",
                    },
                    "BodyAsync" => Body(out body),
                    _ => null,
                }
        );
        responded!(context, response);

        await RefuseAsync(sources[0]);
        await Task.Delay(50);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.NotNull(body);
        Assert.False(body!.IsAlive);
    }

    // Each in a frame of its own, so no local of the test keeps the bytes alive.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Task<byte[]> Body(out WeakReference? reference)
    {
        var bytes = new byte[4096];
        reference = new WeakReference(bytes);
        return Task.FromResult(bytes);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task RefuseAsync(TrackedResponseSource source)
    {
        var captured = await source.Capture(1024, DateTimeOffset.UtcNow.AddSeconds(1));
        Assert.Equal(new BodyCapture(null, null), captured);
    }

    /// <summary>A Playwright object that answers each call with what <c>answer</c> says.</summary>
    public class Fake<T> : DispatchProxy
        where T : class
    {
        private Func<string, object?[], object?> _answer = static (_, _) => null;

        public static T Of(Func<string, object?[], object?> answer)
        {
            var proxy = Create<T, Fake<T>>();
            ((Fake<T>)(object)proxy)._answer = answer;
            return proxy;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            _answer(targetMethod!.Name, args ?? []);
    }
}

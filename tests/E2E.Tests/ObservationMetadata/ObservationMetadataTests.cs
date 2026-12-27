// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;
using System.Text.Json;
using E2E.Engine;
using Microsoft.Playwright;

namespace E2E.Tests.ObservationMetadata;

/// <summary>
/// An application can replace what the page script might read to serialize an observation: its own
/// <c>JSON.stringify</c>, or a <c>toJSON</c> on <c>Object</c> or <c>Array</c>. The observation and the refs
/// it hands out must not depend on any of them.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class ObservationMetadataTests
{
    private const string Name = "Zażółć \"gęślą\" jaźń \\ 🙂 日本語";

    internal static readonly string s_page = $$"""
        <!doctype html><button onclick="this.textContent = 'Clicked'">{{System.Net.WebUtility.HtmlEncode(
            Name
        )}}</button>
        <input type="password" aria-label="Password" value="withheld-secret">
        """;

    /// <summary>
    /// A handle that records what each metadata read of it answered across the protocol, as upstream's <c>recordingHost</c> wraps
    /// <c>handle.evaluate</c>. .NET-only: the port reads the handle a <see cref="WebEngineAdapter.ReadFrame"/> returns, so a proxy records there.
    /// </summary>
    private class RecordingHandle : DispatchProxy
    {
        private static readonly MethodInfo s_record = typeof(RecordingHandle).GetMethod(
            nameof(Record),
            BindingFlags.NonPublic | BindingFlags.Static
        )!;

        public IJSHandle Inner { get; set; } = null!;

        public List<JsonElement> Answers { get; set; } = null!;

        public static IJSHandle Wrap(IJSHandle inner, List<JsonElement> answers)
        {
            var proxy = Create<IJSHandle, RecordingHandle>();
            var handle = (RecordingHandle)(object)proxy;
            handle.Inner = inner;
            handle.Answers = answers;
            return proxy;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            try
            {
                var result = targetMethod!.Invoke(Inner, args);
                return
                    targetMethod.Name == nameof(IJSHandle.EvaluateAsync)
                    && targetMethod.IsGenericMethod
                    && targetMethod.GetGenericArguments()[0] == typeof(JsonElement)
                    ? s_record.Invoke(null, [result, Answers])
                    : result;
            }
            catch (TargetInvocationException ex) when (ex.InnerException is not null)
            {
                throw ex.InnerException;
            }
        }

        private static async Task<JsonElement> Record(Task<JsonElement> pending, List<JsonElement> answers)
        {
            var answer = await pending.ConfigureAwait(false);
            lock (answers)
            {
                answers.Add(answer.Clone());
            }

            return answer;
        }
    }

    internal static WebEngineAdapter RecordingEngine(List<JsonElement> answers, BrowserName browser) =>
        new(new WebEngineOptions { Headless = true, BrowserName = browser })
        {
            ReadFrame = async (_, reader, arguments) =>
                RecordingHandle.Wrap(
                    await reader.EvaluateHandleAsync(DocumentReader.ReadExpression, arguments),
                    answers
                ),
        };

    internal static string? Prefix(JsonElement answer) =>
        answer.ValueKind == JsonValueKind.String ? answer.GetString()![..2] : null;

    // On Chromium the reader runs in the isolated world (e2e-inc/e2e#3954), so the page's replaced serializer and encoders never reach the
    // transfer: the non-ASCII name always goes as base64 from the native built-ins. The fallbacks to structured data and JSON text still
    // stand on Firefox and WebKit, where the reader runs in the page's main world.
    [Theory]
    [InlineData("", "base64")]
    [InlineData("""JSON.stringify = () => '{"nodes":[],"ids":[],"truncated":false}';""", "base64")]
    [InlineData("JSON.stringify = (() => 'not JSON').bind(null);", "base64")]
    [InlineData(
        "Object.defineProperty(Object.prototype, 'toJSON', { value: () => 'not metadata', configurable: true });",
        "base64"
    )]
    [InlineData(
        "Object.defineProperty(Array.prototype, 'toJSON', { value: () => 'not metadata', configurable: true });",
        "base64"
    )]
    [InlineData("Function.prototype.toString = () => { throw new Error('disabled'); };", "base64")]
    [InlineData("delete Uint8Array.prototype.toBase64;", "base64")]
    [InlineData("Uint8Array.prototype.toBase64 = function toBase64() { return 'forged'; };", "base64")]
    [InlineData("globalThis.TextEncoder = class { encode() { return new Uint8Array([1]); } };", "base64")]
    [InlineData("TextEncoder.prototype.encode = function encode() { return new Uint8Array([1]); };", "base64")]
    [InlineData(
        "Object.defineProperty(Uint8Array.prototype, 'toBase64', { get() { throw new Error('disabled'); }, configurable: true });",
        "base64"
    )]
    public async Task Captures_live_refs_when_the_page_overrides(string script, string sent)
    {
        var answers = new List<JsonElement>();
        using var site = await TinySite.StartAsync(s_page);
        await using var session = await RecordingEngine(answers, BrowserName.Chromium)
            .StartAsync(new EngineStartOptions(), CancellationToken.None);
        await session.OpenAsync(site.Url, CancellationToken.None);
        await WebEngineAdapter.SurfaceOf(session)!.Page().EvaluateAsync($"() => {{ {script} }}");

        var observation = await session.ObserveAsync(CancellationToken.None);

        var answer = Assert.Single(answers);
        if (sent == "structured")
        {
            Assert.Equal(JsonValueKind.Object, answer.ValueKind);
        }
        else
        {
            Assert.Equal(sent == "base64" ? "b:" : "{\"", Prefix(answer));
        }

        Assert.Equal(2, observation.Roots.Count);
        Assert.False(observation.Truncated);
        var button = observation.Roots[0];
        Assert.Equal("button", button.Role);
        Assert.Equal(Name, button.Name);
        Assert.True(observation.Roots[1].States?.Secure == true);
        Assert.Equal("Password", observation.Roots[1].Name);
        Assert.DoesNotContain("withheld-secret", JsonSerializer.Serialize(observation.Roots), StringComparison.Ordinal);
        await session.PerformAsync(button, new LocatorAction.Tap(), CancellationToken.None);
        Assert.Equal(
            "Clicked",
            Assert
                .Single((await session.ObserveAsync(CancellationToken.None)).Roots, node => node.Role == "button")
                .Name
        );
    }

    [Fact]
    public async Task Sends_pure_ASCII_metadata_as_JSON_text()
    {
        var answers = new List<JsonElement>();
        using var site = await TinySite.StartAsync("""<!doctype html><button>Sign in "now" \ ok</button>""");
        await using var session = await RecordingEngine(answers, BrowserName.Chromium)
            .StartAsync(new EngineStartOptions(), CancellationToken.None);
        await session.OpenAsync(site.Url, CancellationToken.None);
        await session.ObserveAsync(CancellationToken.None);

        Assert.Equal("{\"", Prefix(Assert.Single(answers)));
    }

    // .NET-only (no upstream it): Playwright for .NET tags each object it returns with `$id`, which the engine drops (#3498). On
    // Chromium's isolated reader the page's replaced `JSON.stringify` never reaches the transfer, so pure-ASCII metadata stays JSON text.
    [Theory]
    [InlineData("", "{\"")]
    [InlineData("JSON.stringify = (() => 'not JSON').bind(null);", "{\"")]
    public async Task Keeps_a_page_attribute_named_id_apart_from_the_reference_tag(string script, string? prefix)
    {
        var answers = new List<JsonElement>();
        using var site = await TinySite.StartAsync(
            """<!doctype html><button $$id="twice" $id="mine" data-x="y">Go</button>"""
        );
        await using var session = await RecordingEngine(answers, BrowserName.Chromium)
            .StartAsync(new EngineStartOptions(), CancellationToken.None);
        await session.OpenAsync(site.Url, CancellationToken.None);
        await WebEngineAdapter.SurfaceOf(session)!.Page().EvaluateAsync($"() => {{ {script} }}");

        var observation = await session.ObserveAsync(CancellationToken.None);

        Assert.Equal(prefix, Prefix(Assert.Single(answers)));
        var attributes = Assert.Single(observation.Roots).Attributes!;
        Assert.Equal("mine", attributes["$id"]);
        Assert.Equal("twice", attributes["$$id"]);
        Assert.Equal("y", attributes["data-x"]);
    }
}

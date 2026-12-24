// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using E2E.Engine;

namespace E2E.Tests.TransformedFrames;

/// <summary>
/// The pages and helpers of upstream's <c>transformed-frames.test.ts</c> (<c>packages/web/tests/integration</c>): a document of two
/// buttons in an iframe that a CSS transform moves, scales, mirrors or turns.
/// </summary>
internal static class TransformedFramesPages
{
    /// <summary>Upstream's <c>FRAME_DOCUMENT</c>.</summary>
    public const string FrameDocument =
        "<style>body{margin:0}button{display:block;float:left;width:100px;height:40px;margin:0;border:0}</style>"
        + "<button onclick='top.clicked.push(this.textContent)'>Left</button>"
        + "<button onclick='top.clicked.push(this.textContent)'>Right</button>";

    /// <summary>Upstream's <c>PAGE</c>.</summary>
    public const string Page = "<!doctype html><style>body{margin:0}</style><script>window.clicked = []</script>";

    /// <summary>Upstream's <c>ROUTES</c>.</summary>
    public static readonly IReadOnlyDictionary<string, string> Routes = new Dictionary<string, string>
    {
        ["/moved"] = Framed("transform:translate(30px, 20px)"),
        ["/mirrored"] = Framed("transform:scaleX(-1)"),
        ["/turned"] = Framed("transform:rotate(180deg)"),
        ["/scaled"] = Framed("transform:scale(2);transform-origin:0 0"),
        ["/pushed"] = Framed("translate:0 0 100px", iframe =>
            $"<div style=\"display:flow-root;perspective:200px;perspective-origin:0 0\">{iframe}</div>"
        ),
        ["/unchanged"] = Framed("scale:1;rotate:0deg"),
        ["/in-inline"] = Framed("", iframe => $"<span style=\"transform:scale(2)\">{iframe}</span>"),
        ["/in-contents"] = Framed("", iframe => $"<div style=\"display:contents;transform:scale(2)\">{iframe}</div>"),
        ["/in-perspective"] = Framed("transform:rotateY(50deg)", iframe =>
            $"<div style=\"perspective:300px\">{iframe}</div>"
        ),
        ["/in-perspective-pushed"] = Framed("translate:0 0 120px;transform:rotateY(30deg)", iframe =>
            $"<div style=\"perspective:300px\">{iframe}</div>"
        ),
        ["/in-dialog"] = Framed("", iframe =>
            $"<div style=\"transform:scaleX(-1)\"><dialog style=\"margin:0;padding:0;border:0;width:300px;height:140px\">{iframe}</dialog></div><script>document.querySelector('dialog').showModal()</script>"
        ),
        ["/offset-calc"] = Framed("translate:calc(10% + 2px) 3px"),
        ["/fractional"] = Framed("width:33.3333%"),
        ["/turned-twice"] = Framed("transform:rotateY(60deg)", iframe =>
            $"<div style=\"width:300px;transform:rotateY(60deg);transform-style:preserve-3d\">{iframe}</div>"
        ),
        ["/flattened"] = Framed("transform:rotateY(-120deg)", iframe =>
            $"<div style=\"width:300px;transform:rotateY(60deg);transform-style:preserve-3d;opacity:.5\">{iframe}</div>"
        ),
        ["/flipped-twice"] = Framed("transform:rotateY(180deg)", iframe =>
            $"<div style=\"width:300px;transform:rotateY(180deg);transform-style:preserve-3d\">{iframe}</div>"
        ),
        ["/barely-widened"] =
            $"{Page}<iframe style=\"display:block;border:0;width:2000px;height:40px;transform-origin:0 0;transform:scaleX(1.0005)\" srcdoc=\"<style>body{{margin:0}}button{{display:block;width:2000px;height:40px;margin:0;border:0}}</style><button>Left</button>\"></iframe>",
        ["/barely-narrowed"] =
            $"{Page}<iframe style=\"display:block;border:0;width:1000px;height:40px;transform-origin:0 0;transform:scaleX(0.9992)\" srcdoc=\"<style>body{{margin:0}}button{{display:block;width:1000px;height:40px;margin:0;border:0}}</style><button>Left</button>\"></iframe>",
        ["/turned-back"] = Framed("transform:rotateY(40deg);pointer-events:auto", iframe =>
            $"<div style=\"width:300px;transform:rotateY(-40deg);transform-style:preserve-3d;pointer-events:none\">{iframe}</div>"
        ),
        ["/on-path"] = Framed("offset-path:path('M 150 70 L 0 70');offset-rotate:auto"),
        ["/upright-middle"] = Framed("rotate:360deg"),
        ["/nested-upright"] =
            $"{Page}<iframe style=\"display:block;border:10px solid black;padding:15px;width:400px;height:200px;transform:scale(2);transform-origin:0 0\" src=\"/upright-middle\"></iframe>",
        ["/nested-scaled"] =
            $"{Page}<iframe style=\"display:block;border:0;width:500px;height:200px;margin:10px;transform:scale(2);transform-origin:0 0\" src=\"/scaled\"></iframe>",
        ["/in-form"] = Framed("", iframe => $"<form><input type=\"hidden\" name=\"matches\">{iframe}</form>"),
        ["/dialog-tilted"] = Framed("", iframe =>
            $"<div style=\"perspective:250px\"><dialog style=\"margin:0;padding:0;border:0;width:300px;height:140px;transform:rotateY(20deg)\">{iframe}</dialog></div><script>document.querySelector('dialog').showModal()</script>"
        ),
        ["/bordered-perspective"] = Framed(
            "border:10px solid black;padding:15px;transform:perspective(200px) scale(2);transform-origin:0 0"
        ),
        ["/bordered-scaled"] = Framed("border:10px solid black;padding:15px;transform:scale(2);transform-origin:0 0"),
        ["/full-turn"] = Framed("transform:rotate(360deg)"),
    };

    /// <summary>Upstream's <c>framed</c>: the page, with an iframe of <see cref="FrameDocument"/> that <paramref name="style"/> styles, inside <paramref name="wrap"/>.</summary>
    public static string Framed(string style, Func<string, string>? wrap = null)
    {
        var iframe =
            $"<iframe style=\"display:block;border:0;width:200px;height:40px;margin:50px;{style}\" srcdoc=\"{FrameDocument}\"></iframe>";
        return Page + (wrap is null ? iframe : wrap(iframe));
    }

    /// <summary>Serves <see cref="Routes"/> by path, as upstream's test server does.</summary>
    public static Task<TinySite> ServeRoutesAsync() =>
        TinySite.StartAsync(async context =>
        {
            var path = context.Request.Url!.AbsolutePath;
            if (Routes.TryGetValue(path, out var html))
            {
                await TinySite.RespondAsync(context, html);
                return;
            }

            var missing = Encoding.UTF8.GetBytes("not found");
            context.Response.StatusCode = (int)HttpStatusCode.NotFound;
            context.Response.ContentType = "text/html";
            await context.Response.OutputStream.WriteAsync(missing);
            context.Response.Close();
        });

    /// <summary>Upstream's <c>named</c>: the first node named <paramref name="name"/> in the trees under <paramref name="nodes"/>.</summary>
    public static SemanticNode? Named(IEnumerable<SemanticNode> nodes, string name)
    {
        foreach (var node in nodes)
        {
            if (node.Name == name)
            {
                return node;
            }

            if (Named(node.Children ?? [], name) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>Observes the open page until the frame has loaded and the node named "Left" is in the tree (upstream's <c>vi.waitFor</c> over <c>observe</c>).</summary>
    public static async Task<SemanticNode> ObserveLeftAsync(IEngineSession session)
    {
        var until = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (true)
        {
            var found = Named((await session.ObserveAsync(CancellationToken.None)).Roots, "Left");
            if (found is not null)
            {
                return found;
            }

            if (DateTime.UtcNow >= until)
            {
                throw new TimeoutException("the frame has not loaded");
            }

            await Task.Delay(50);
        }
    }

    /// <summary>The box of a node as upstream's <c>toEqual</c> reads it: exact, or <c>expect.closeTo(value, digits)</c> where <paramref name="digits"/> is given.</summary>
    public static void AssertBox(
        string route,
        (double X, double Y, double Width, double Height)? expected,
        BoundingBox? actual,
        int? digits = null
    )
    {
        if (expected is null)
        {
            Assert.True(actual is null, route + ": expected no box, got " + actual);
            return;
        }

        Assert.True(actual is not null, route + ": expected a box, got none");
        var (x, y, width, height) = expected.Value;
        AssertClose(route + " x", x, actual.X, digits);
        AssertClose(route + " y", y, actual.Y, digits);
        AssertClose(route + " width", width, actual.Width, digits);
        AssertClose(route + " height", height, actual.Height, digits);
    }

    private static void AssertClose(string what, double expected, double actual, int? digits)
    {
        var tolerance = digits is { } places ? Math.Pow(10, -places) / 2 : 0;
        Assert.True(
            Math.Abs(expected - actual) <= tolerance,
            what
                + ": expected "
                + expected.ToString(CultureInfo.InvariantCulture)
                + ", got "
                + actual.ToString(CultureInfo.InvariantCulture)
        );
    }

    /// <summary>A probe for the observed <paramref name="node"/>: <paramref name="source"/> inside its document, along the frame path the observation listed (upstream's <c>{ kind: 'custom', type: 'observedTarget', ... }</c>).</summary>
    public static LocatorExpression ForObservedTarget(SemanticNode node, LocatorExpression source) =>
        new()
        {
            Kind = "custom",
            Type = FrameProbe.Type,
            CustomValue = new CustomLocatorValue(
                new JsonArray([.. new[] { node.Ref.Id }.Concat(node.FramePath!).Select(part => (JsonNode?)part)])
            ),
            Source = source,
        };
}

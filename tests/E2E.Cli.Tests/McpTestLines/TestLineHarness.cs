// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Cli.Mcp;
using E2E.Cli.Session;
using E2E.Cli.SessionTools;
using E2E.Engine;

namespace E2E.Cli.Tests.McpTestLines;

/// <summary>
/// One node on the fake screen, as upstream's <c>Fake</c>: what observe lists and what the live look reads. Every node is 100 by 20
/// at x 0, so no two boxes overlap.
/// </summary>
internal sealed record Fake(
    string Id,
    string? Role = null,
    string? Name = null,
    string? Text = null,
    string? TestId = null,
    string? Placeholder = null,
    double Y = 0,
    bool Hidden = false,
    IReadOnlyList<string>? FramePath = null,
    params Fake[] Children
)
{
    public SemanticNode ToNode() =>
        new SemanticNode(
            new NodeRef(Id, ""),
            Role: Role,
            Name: Name,
            Text: Text,
            TestId: TestId,
            States: new SemanticNodeStates(Hidden: Hidden),
            Rect: new BoundingBox(0, Y, 100, 20),
            FramePath: FramePath,
            Children: [.. Children.Select(child => child.ToNode())],
            Attributes: Placeholder is null ? null : new Dictionary<string, string> { ["placeholder"] = Placeholder }
        );
}

/// <summary>
/// A session's test lines over one screen: the nodes the newest observation listed and the nodes the live look reads, resolved by the
/// port's own locator resolver, as upstream's <c>harness</c> resolves them from a table of what each locator matches. A point maps
/// through a screenshot at twice the CSS pixels, as upstream's harness presenter holds one, once a <c>screenshot</c> ran; the hit test
/// finds the first listed node whose box holds the point's height, as upstream's point-tools stub does.
/// </summary>
internal sealed class TestLineHarness
{
    private int _resolves;

    private bool _screenshotTaken;

    public TestLineHarness(
        IReadOnlyList<Fake> screen,
        IReadOnlyList<Fake>? live = null,
        bool observed = true,
        string? testRan = null,
        bool hasAgent = false,
        IReadOnlyCollection<ExecutorVerb>? verbs = null,
        Func<int?>? tab = null,
        Func<Task<bool?>>? isPrimary = null,
        Func<LocatorExpression, IReadOnlyList<SemanticNode>>? resolve = null
    )
    {
        var listed = new Fake("root", "document", "Page", Children: [.. screen]).ToNode();
        var seen = new Observation
        {
            Route = "/",
            Roots = [new Fake("root", "document", "Page", Children: [.. live ?? screen]).ToNode()],
        };
        Lines = new SessionTestLines(
            new TestLineOptions
            {
                Newest = () => observed ? [listed] : null,
                Tab = tab,
                IsPrimary = isPrimary is null ? null : _ => isPrimary(),
                Redact = text => text.Replace("sk-live-0000", "<secret:apiKey>", StringComparison.Ordinal),
                AppBase = new Uri("http://127.0.0.1:4100/"),
                Fills = new TestLineFills(
                    [new TestLineCredential("admin", "ada@example.test", "admin.password")],
                    ["apiKey"]
                ),
                TestRan = testRan,
                HasAgent = hasAgent,
                PointOf = (x, y) =>
                    _screenshotTaken
                        ? PointTap.ImagePointToViewport(
                            new Point(x, y),
                            new ExecutorPixels([], "image/png", 1600, 1200, 2, 0),
                            new TraceViewport(800, 600)
                        )
                        : null,
                HitTest = (point, _) =>
                {
                    var control = screen.FirstOrDefault(fake => point.Y >= fake.Y && point.Y <= fake.Y + 20);
                    return Task.FromResult(
                        new PointHit(
                            point,
                            control is null ? null : new ExecutorTarget(control.Id),
                            null,
                            control?.Id ?? "nothing the screen lists is there"
                        )
                    );
                },
                Verbs = (verbs ?? Enum.GetValues<ExecutorVerb>()).ToHashSet(),
                Resolve = () =>
                    (expression, _) =>
                    {
                        _resolves++;
                        return Task.FromResult(
                            resolve is null ? LocatorResolver.Resolve(seen, expression) : resolve(expression)
                        );
                    },
            }
        );
    }

    public SessionTestLines Lines { get; }

    /// <summary>How many locators the session tried on the live screen.</summary>
    public int Resolves => _resolves;

    /// <summary>Runs one grammar tool through the session's wrapping and returns its text.</summary>
    public async Task<string> RunAsync(string tool, string args = "{}", Func<Task<string>>? action = null)
    {
        if (tool == "screenshot")
        {
            _screenshotTaken = true;
        }

        var inner = new CatalogTool
        {
            InputSchema = JsonDocument.Parse("{}").RootElement,
            Execute = async (_, _) => action is null ? "done #" + tool + "\n\nScreen changes" : await action(),
        };
        var wrapped = Lines.Wrap(tool, inner);
        return (string)(await wrapped.Execute!(JsonDocument.Parse(args).RootElement, CancellationToken.None))!;
    }

    /// <summary>The line a result carries after its lead, or why it has none.</summary>
    public static string NoteOf(string text) => text.Split('\n')[1];
}

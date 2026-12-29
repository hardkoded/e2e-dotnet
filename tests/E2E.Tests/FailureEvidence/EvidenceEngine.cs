// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;
using E2E.Reports;

namespace E2E.Tests.FailureEvidence;

/// <summary>
/// An engine over a page of buttons that masks its screenshots, and writes down what it was asked, as upstream's fake engine does
/// (<c>createFakeEngine</c>, <c>tests/helpers/fake-engine.ts</c>). <see cref="OnObserve"/> runs before every observation.
/// </summary>
internal sealed class EvidenceEngine
{
    private readonly string[] _buttons;
    private readonly List<string> _operations = [];
    private Engine<object>? _engine;

    public EvidenceEngine(params string[] buttons) => _buttons = buttons;

    // Built on first use: <see cref="CapturesPixels"/> is set by an initializer, which runs after the constructor.
    public Engine<object> Engine => _engine ??= TestEngines.Of("fake", Open, version: "0");

    private EngineSessionHandle Open() =>
        new()
        {
            Observe = (_, call) => ObserveCore(call.Signal),
            Locate = async (expression, call) =>
            {
                var observed = await ObserveCore(call.Signal).ConfigureAwait(false);
                return E2E.LocatorResolver.Resolve(
                    new Observation { Route = Route, Roots = [observed.Root] },
                    expression,
                    expression.IncludeHidden
                );
            },
            Perform = (_, _, _) => Task.CompletedTask,
            Actions = new EngineActions
            {
                Kinds =
                [
                    .. EngineActionKinds.Locator.Where(kind =>
                        kind is not ("swipe" or "scrollIntoView" or "setInputFiles")
                    ),
                ],
            },
            Navigate = (_, _) => Task.CompletedTask,
            Artifacts = CapturesPixels
                ? new EngineArtifacts
                {
                    Screenshot = (_, _) =>
                    {
                        Note("screenshot");
                        var png = ImageOps.EncodePng(new RgbaImage(80, 40, new byte[80 * 40 * 4]));
                        return Task.FromResult(Blob.FromBytes(png, "image/png"));
                    },
                }
                : null,
        };

    private async Task<EngineSnapshot> ObserveCore(CancellationToken signal)
    {
        Note("observe");
        if (OnObserve is { } before)
        {
            await before(signal).ConfigureAwait(false);
        }

        return new EngineSnapshot(
            new SemanticNode(
                new NodeRef("root", ""),
                Role: "document",
                Children:
                [
                    .. _buttons.Select(
                        (name, index) => new SemanticNode(new NodeRef("b" + index, ""), Role: "button", Name: name)
                    ),
                ]
            ),
            new ViewportSize { Width = 40, Height = 20 }
        )
        {
            Location = Route,
        };
    }

    public const string Route = "http://127.0.0.1:4599/";

    /// <summary>Whether the engine declares screenshots; upstream's fake engine does with <c>artifacts: true</c>.</summary>
    public bool CapturesPixels { get; init; } = true;

    /// <summary>Runs before every observation; a wait, or a throw. Set it once the test body has failed to leave the failure's own look to it.</summary>
    public Func<CancellationToken, Task>? OnObserve { get; set; }

    /// <summary>What the engine was asked, in order: <c>observe</c> and <c>screenshot</c>.</summary>
    public IReadOnlyList<string> Operations
    {
        get
        {
            lock (_operations)
            {
                return [.. _operations];
            }
        }
    }

    public int Count(string operation) => Operations.Count(candidate => candidate == operation);

    private void Note(string operation)
    {
        lock (_operations)
        {
            _operations.Add(operation);
        }
    }
}

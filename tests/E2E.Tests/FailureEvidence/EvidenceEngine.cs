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
    private EngineHandle? _handle;
    private string? _artifactsDir;

    public EvidenceEngine(params string[] buttons) => _buttons = buttons;

    // Built on first use: <see cref="CapturesPixels"/> is set by an initializer, which runs after the constructor.
    public EngineHandle Handle => _handle ??= BuildHandle();

    private async Task<EngineSnapshot> ObserveCore(OperationContext context)
    {
        Note("observe");
        if (OnObserve is { } before)
        {
            await before(context.Signal).ConfigureAwait(false);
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

    private EngineHandle BuildHandle() =>
        EngineManifest.DefineEngine(
            new EngineSpec
            {
                Name = "fake",
                Version = "0",
                SpiVersion = EngineManifest.SpiVersion,
                Platform = "fake",
                Observe = (context, options) => ObserveCore(context),
                Locate = async (expression, context) =>
                {
                    var observed = await ObserveCore(context).ConfigureAwait(false);
                    return E2E.LocatorResolver.Resolve(
                        new Observation { Route = Route, Roots = [observed.Root] },
                        expression,
                        expression.IncludeHidden
                    );
                },
                Perform = (nodeRef, action, context) => Task.CompletedTask,
                Actions =
                [
                    .. EngineActionKinds.Locator.Where(kind =>
                        kind is not ("swipe" or "scrollIntoView" or "setInputFiles")
                    ),
                ],
                Session = new EngineSessionSpec { Open = (url, context) => Task.CompletedTask },
                Artifacts = CapturesPixels
                    ? new EngineArtifactsSpec
                    {
                        Screenshot = async (label, context, _) =>
                        {
                            Note("screenshot");
                            var png = ImageOps.EncodePng(new RgbaImage(80, 40, new byte[80 * 40 * 4]));
                            var relative = $"screenshots/{label}.png";
                            var file = Path.Combine(_artifactsDir!, relative);
                            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                            await File.WriteAllBytesAsync(file, png, context.Signal).ConfigureAwait(false);
                            return relative;
                        },
                    }
                    : null,
                StartAttempt = context =>
                {
                    _artifactsDir = context.ArtifactsDir;
                    return Task.CompletedTask;
                },
            }
        );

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

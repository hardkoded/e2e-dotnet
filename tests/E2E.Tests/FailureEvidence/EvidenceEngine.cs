// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;

namespace E2E.Tests.FailureEvidence;

/// <summary>
/// An engine over a page of buttons that masks its screenshots, and writes down what it was asked, as upstream's fake engine does
/// (<c>createFakeEngine</c>, <c>tests/helpers/fake-engine.ts</c>). <see cref="OnObserve"/> runs before every observation.
/// </summary>
internal sealed class EvidenceEngine(params string[] buttons) : IEngine
{
    private readonly string[] _buttons = buttons;
    private readonly List<string> _operations = [];

    public string Platform => "fake";

    public string Version => "0";

    public EngineCapabilities Capabilities =>
        EngineCapabilities.Observation
        | EngineCapabilities.Actions
        | EngineCapabilities.Location
        | (CapturesPixels ? EngineCapabilities.Screenshot : 0);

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

    public Task<IEngineSession> StartAsync(EngineStartOptions options, CancellationToken cancellationToken) =>
        Task.FromResult<IEngineSession>(new Session(this, options.ArtifactsDir));

    private void Note(string operation)
    {
        lock (_operations)
        {
            _operations.Add(operation);
        }
    }

    private sealed class Session(EvidenceEngine engine, string? artifactsDir) : IEngineSession
    {
        public string Route => "http://127.0.0.1:4599/";

        public Task OpenAsync(string url, CancellationToken cancellationToken) => Task.CompletedTask;

        public async Task<IReadOnlyList<SemanticNode>> LocateAsync(
            LocatorExpression expression,
            TimeSpan timeout,
            CancellationToken cancellationToken
        ) =>
            [
                .. E2E.LocatorResolver.Resolve(
                    await ObserveAsync(cancellationToken),
                    expression,
                    expression.IncludeHidden
                ),
            ];

        public async Task<Observation> ObserveAsync(CancellationToken cancellationToken)
        {
            engine.Note("observe");
            if (engine.OnObserve is { } before)
            {
                await before(cancellationToken).ConfigureAwait(false);
            }

            return new Observation
            {
                Route = Route,
                Viewport = new TraceViewport(40, 20),
                Roots =
                [
                    new SemanticNode(
                        new NodeRef("root", ""),
                        Role: "document",
                        Children:
                        [
                            .. engine._buttons.Select(
                                (name, index) =>
                                    new SemanticNode(new NodeRef("b" + index, ""), Role: "button", Name: name)
                            ),
                        ]
                    ),
                ],
            };
        }

        public Task PerformAsync(SemanticNode node, LocatorAction action, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task PressAsync(string key, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<EngineScreenshot> ScreenshotAsync(CancellationToken cancellationToken)
        {
            engine.Note("screenshot");
            return Task.FromResult(
                new EngineScreenshot(
                    ImageOps.EncodePng(new RgbaImage(80, 40, new byte[80 * 40 * 4])),
                    2,
                    MaskedRegionCount: 0
                )
            );
        }

        // Upstream's `artifacts.screenshot`: the masked capture as a file under the attempt's artifacts, answered as its relative path.
        public async Task<string> ScreenshotArtifactAsync(string? label, CancellationToken cancellationToken)
        {
            var shot = await ScreenshotAsync(cancellationToken).ConfigureAwait(false);
            var relative = $"screenshots/{label}.png";
            var file = Path.Combine(artifactsDir!, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            await File.WriteAllBytesAsync(file, shot.Png, cancellationToken).ConfigureAwait(false);
            return relative;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

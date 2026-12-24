// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;

namespace E2E.Tests.ScreenshotAssertions;

/// <summary>
/// An engine that shows a screen the test chooses: a white viewport with one button drawn in another color.
/// The tree lists the button and a clock, so locators resolve and have boxes to cut and mask.
/// </summary>
internal sealed class ScreenEngine
{
    public const int Width = 1280;
    public const int Height = 720;
    public static readonly BoundingBox Button = new(100, 50, 40, 20);

    public static readonly (byte R, byte G, byte B) White = (255, 255, 255);
    public static readonly (byte R, byte G, byte B) Blue = (0, 0, 255);
    public static readonly (byte R, byte G, byte B) Red = (255, 0, 0);

    private EngineHandle? _handle;

    // Built on first use: <see cref="FullPage"/> and <see cref="WithSecureField"/> are set by initializers, which run after the constructor.
    public EngineHandle Handle =>
        _handle ??= EngineManifest.DefineEngine(
            new EngineSpec
            {
                AppIdentity = (_, _) => "test-app",
                Name = "fake",
                Version = "0",
                Platform = "fake",
                DomClasses = DomClasses,
                Observe = async (context, options) =>
                    EngineHandleWrap.SnapshotOf(await ObserveCoreAsync(options, context.Signal).ConfigureAwait(false)),
                Locate = async (expression, context) =>
                {
                    var observation = await ObserveCoreAsync(null, context.Signal).ConfigureAwait(false);
                    var located = Unwrap(expression);
                    return E2E.LocatorResolver.Resolve(observation, located, located.IncludeHidden);
                },
                Perform = (nodeRef, action, context) => Task.CompletedTask,
                Actions = [.. EngineActionKinds.Locator.Where(kind => kind is not "setInputFiles")],
                Session = new EngineSessionSpec { Open = (url, context) => Task.CompletedTask },
                Artifacts = new EngineArtifactsSpec
                {
                    Screenshot = (_, context) =>
                        Task.FromException<Blob>(
                            new EngineException(
                                "UNSUPPORTED_CAPABILITY",
                                "screenshots is not supported by this engine."
                            )
                        ),
                },
            }
        );

    /// <summary>The screen of the next capture.</summary>
    public Func<EngineScreenshot?> Current { get; set; } = () => Shot(White, Blue);

    /// <summary>Every look that asked for pixels, as it asked (upstream's <c>asked</c>).</summary>
    public List<ObserveOptions> Asked { get; } = [];

    /// <summary>Answers a pixels request with the regions it masked and no image, as an engine does that withheld a screenshot it could not mask.</summary>
    public int? WithheldMaskedRegions { get; set; }

    /// <summary>Runs before every capture; a wait that ignores cancellation, or a throw.</summary>
    public Func<Task>? BeforeCapture { get; set; }

    public bool WithSecureField { get; init; }

    /// <summary>Upstream's <c>domClasses</c>: the located nodes are DOM elements.</summary>
    public bool DomClasses { get; init; }

    /// <summary>The box the tree gives the button.</summary>
    public BoundingBox ButtonRect { get; init; } = Button;

    /// <summary>The clock is hidden and keeps its box.</summary>
    public bool ClockHidden { get; init; }

    /// <summary>Captures the whole page; without it a <c>fullPage</c> observation is <c>UNSUPPORTED_CAPABILITY</c>, as an engine that captures the viewport only throws.</summary>
    public bool FullPage { get; init; }

    /// <summary>How many regions the engine reports it masked; null reports as many as the screen has secure fields.</summary>
    public int? MaskedRegions { get; set; }

    /// <summary>False for an engine that cannot say how many regions it masked.</summary>
    public bool ReportsMaskedRegions { get; init; } = true;

    public int Captures { get; private set; }

    /// <summary>A screen of one background color with the button drawn in another, <paramref name="scale"/> image pixels per viewport pixel.</summary>
    public static EngineScreenshot Shot(
        (byte R, byte G, byte B) background,
        (byte R, byte G, byte B) button,
        int scale = 1
    )
    {
        var width = Width * scale;
        var height = Height * scale;
        var data = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var inButton =
                    x >= Button.X * scale
                    && x < (Button.X + Button.Width) * scale
                    && y >= Button.Y * scale
                    && y < (Button.Y + Button.Height) * scale;
                var (r, g, b) = inButton ? button : background;
                var at = ((y * width) + x) * 4;
                data[at] = r;
                data[at + 1] = g;
                data[at + 2] = b;
                data[at + 3] = 255;
            }
        }

        return new EngineScreenshot(ImageOps.EncodePng(new RgbaImage(width, height, data)), scale, 0);
    }

    /// <summary>A white page <paramref name="height"/> CSS pixels tall and as wide as the viewport, at one image pixel per CSS pixel, scrolled down by <paramref name="scrollY"/>.</summary>
    public static EngineScreenshot Page(int height, int scrollY) => Page(height, scrollY, 1);

    /// <summary>A white page <paramref name="height"/> CSS pixels tall and as wide as the viewport, <paramref name="scale"/> image pixels per CSS pixel, scrolled down by <paramref name="scrollY"/>.</summary>
    public static EngineScreenshot Page(int height, int scrollY, int scale)
    {
        var width = Width * scale;
        var data = new byte[width * height * scale * 4];
        Array.Fill(data, (byte)255);
        return new EngineScreenshot(
            ImageOps.EncodePng(new RgbaImage(width, height * scale, data)),
            scale,
            0,
            new Point(0, scrollY)
        );
    }

    /// <summary>The session a test that drives a <see cref="Screen"/> directly starts on this engine, as <see cref="ScreenProject.OpenScreenAsync"/> does.</summary>
    internal IEngineSession StartSession() => new Session(this);

    private async Task<Observation> ObserveCoreAsync(ObserveOptions? options, CancellationToken cancellationToken)
    {
        List<SemanticNode> children =
        [
            new SemanticNode(new NodeRef("button", ""), Role: "button", Name: "Submit", Rect: ButtonRect),
            new SemanticNode(
                new NodeRef("clock", ""),
                Role: "text",
                Name: "Clock",
                TestId: "clock",
                States: ClockHidden ? new SemanticNodeStates(Hidden: true) : null,
                Rect: new BoundingBox(300, 10, 50, 10)
            ),
        ];
        if (WithSecureField)
        {
            children.Add(
                new SemanticNode(
                    new NodeRef("password", ""),
                    Role: "textbox",
                    Name: "Password",
                    States: new SemanticNodeStates(Secure: true),
                    Rect: new BoundingBox(500, 100, 60, 20)
                )
            );
        }

        if (options?.FullPage == true && !FullPage)
        {
            throw new EngineException("UNSUPPORTED_CAPABILITY", "the fake engine captures the viewport only");
        }

        EngineScreenshot? pixels = null;
        int? maskedRegionCount = null;
        if (options?.Pixels == true)
        {
            Asked.Add(options);
            Captures++;
            if (BeforeCapture is { } before)
            {
                await before().ConfigureAwait(false);
            }

            if (WithheldMaskedRegions is { } withheld)
            {
                maskedRegionCount = withheld;
            }
            else
            {
                pixels = Current() is { } shot
                    ? shot with
                    {
                        MaskedRegionCount = ReportsMaskedRegions ? MaskedRegions ?? (WithSecureField ? 1 : 0) : null,
                    }
                    : null;
            }
        }

        return new Observation
        {
            Route = "/",
            Viewport = new TraceViewport(Width, Height),
            Pixels = pixels,
            MaskedRegionCount = maskedRegionCount,
            Roots = [new SemanticNode(new NodeRef("root", ""), Role: "document", Children: children)],
        };
    }

    // A frame's query is a custom node around the query inside it (upstream's fake <c>gadget</c>).
    private static LocatorExpression Unwrap(LocatorExpression expression) =>
        expression is { Kind: "custom", Source: { } source } ? source : expression;

    private sealed class Session(ScreenEngine engine) : IEngineSession
    {
        public string Route => "/";

        public Task OpenAsync(string url, CancellationToken cancellationToken) => Task.CompletedTask;

        public async Task<IReadOnlyList<SemanticNode>> LocateAsync(
            LocatorExpression expression,
            TimeSpan timeout,
            CancellationToken cancellationToken
        ) =>
            [
                .. E2E.LocatorResolver.Resolve(
                    await engine.ObserveCoreAsync(null, cancellationToken).ConfigureAwait(false),
                    Unwrap(expression),
                    Unwrap(expression).IncludeHidden
                ),
            ];

        public Task<Observation> ObserveAsync(CancellationToken cancellationToken) =>
            engine.ObserveCoreAsync(null, cancellationToken);

        public Task<Observation> ObserveAsync(
            ObserveOptions? options,
            TimeSpan timeout,
            CancellationToken cancellationToken
        ) => engine.ObserveCoreAsync(options, cancellationToken);

        public Task PerformAsync(SemanticNode node, LocatorAction action, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task PressAsync(string key, CancellationToken cancellationToken) => Task.CompletedTask;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

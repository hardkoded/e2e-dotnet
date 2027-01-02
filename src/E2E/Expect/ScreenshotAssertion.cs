// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using E2E.Internal;

namespace E2E;

/// <summary>
/// <c>toHaveScreenshot</c>: the screen, or one locator's box on it, compared against a PNG stored beside the test
/// file. The engine captures the viewport; everything else happens here.
/// </summary>
internal static partial class ScreenshotAssertion
{
    /// <summary>One call in one attempt.</summary>
    private sealed class Run(
        Screen screen,
        ScreenshotContext store,
        string api,
        string? message,
        ScreenshotCall call,
        string file,
        string shown,
        Func<CancellationToken, Task<Capture>> capture,
        ReadWindow reads
    )
    {
        public Screen Screen { get; } = screen;

        public ScreenshotContext Store { get; } = store;

        public string Api { get; } = api;

        /// <summary>The caller's message, which opens every failure.</summary>
        public string? Message { get; } = message;

        public ScreenshotCall Call { get; } = call;

        public string File { get; } = file;

        public string Shown { get; } = shown;

        public Func<CancellationToken, Task<Capture>> Capture { get; } = capture;

        /// <summary>The reads of the call: the last capture may run past the deadline, up to the slowest so far.</summary>
        public ReadWindow Reads { get; } = reads;
    }

    /// <summary>Runs one call as an assertion: of the whole screen when <paramref name="subject"/> is null, else of the one node it matches.</summary>
    public static Task ExpectScreenshotAsync(
        Screen screen,
        Locator? subject,
        bool negated,
        string? message,
        string? name,
        ScreenScreenshotOptions? options,
        string? callerFile,
        CancellationToken cancellationToken
    )
    {
        var api = "expect." + (negated ? "not." : "") + "toHaveScreenshot";
        return screen.Screenshots is { Ignore: true } store
            ? IgnoreScreenshotAsync(screen, store, api, subject, name, options)
            : RunScreenshotAsync(screen, api, subject, negated, message, name, options, callerFile, cancellationToken);
    }

    // Upstream's `store.ignore` branch of `expectScreenshot`: the arguments are still checked, and the step stays so the report shows the comparison the run left out.
    // It verifies like the pass it stands for, or the replay cache would evict every recording this was the only check of.
    private static async Task IgnoreScreenshotAsync(
        Screen screen,
        ScreenshotContext store,
        string api,
        Locator? subject,
        string? name,
        ScreenScreenshotOptions? options
    )
    {
        var call = ParseScreenshotCall(api[7..], screen, store, subject, name, options);
        await screen.RunStepAsync(
            StepKind.Assertion,
            api,
            Subject(subject) + " vs " + call.Stem + ".png (ignored)",
            () =>
            {
                screen.NotifyVerified();
                return Task.CompletedTask;
            },
            verifies: true
        );
    }

    private static Task RunScreenshotAsync(
        Screen screen,
        string api,
        Locator? subject,
        bool negated,
        string? message,
        string? name,
        ScreenScreenshotOptions? options,
        string? callerFile,
        CancellationToken cancellationToken
    ) =>
        screen.RunStepAsync(
            StepKind.Assertion,
            api,
            Subject(subject),
            () =>
                ExpectScreenshotCoreAsync(
                    screen,
                    subject,
                    negated,
                    message,
                    name,
                    options,
                    callerFile,
                    cancellationToken
                ),
            verifies: true
        );

    private static async Task ExpectScreenshotCoreAsync(
        Screen screen,
        Locator? subject,
        bool negated,
        string? message,
        string? name,
        ScreenScreenshotOptions? options,
        string? callerFile,
        CancellationToken cancellationToken
    )
    {
        var api = (negated ? "not." : "") + "toHaveScreenshot";
        var store = screen.Screenshots
            ?? throw new TestException(
                "UNSUPPORTED_CAPABILITY",
                api + " keeps screenshots beside a test file, so it runs only inside a test"
            );
        var call = ParseScreenshotCall(api, screen, store, subject, name, options);
        var file = store.FileOf(call.Stem, callerFile)
            ?? throw new TestException("INVALID_ARGUMENT", api + " could not tell which test file it was called from");
        var shown = Shown(store, file);
        var token = screen.Token(cancellationToken);
        var deadline = screen.Engine.AssertionDeadlineFor(call.Timeout, api + " option");

        var reads = screen.Reads(deadline);
        var capturer = new Capturer(screen, store, api, subject, call, reads);
        var run = new Run(
            screen,
            store,
            api,
            message,
            call,
            file,
            shown,
            async token =>
            {
                try
                {
                    return await capturer.CaptureAsync(token).ConfigureAwait(false);
                }
                catch (TestException ex)
                {
                    var labelled = ExpectHeading.LabelAmbiguous(ex, message);
                    if (ReferenceEquals(labelled, ex))
                    {
                        throw;
                    }

                    throw labelled;
                }
            },
            reads
        );
        var expected = System.IO.File.Exists(file) ? ReadStored(run, !negated && store.Update) : null;
        if (expected is not null && (negated || !store.Update) && store.HasWritten(file))
        {
            throw Failure(
                run,
                subject,
                shown
                    + " was written earlier in this run and is not reviewed yet: look at it, commit it, and run again",
                "unreviewed stored screenshot"
            );
        }

        if (negated)
        {
            await ExpectDifferentAsync(run, subject, expected, deadline, token).ConfigureAwait(false);
        }
        else if (await MatchOrSettleAsync(run, subject, expected, deadline, token).ConfigureAwait(false) is { } settled)
        {
            await KeepAsync(run, subject, expected, settled).ConfigureAwait(false);
        }

        screen.NotifyVerified();
    }

    private static string Subject(Locator? subject) => subject is null ? "screen" : subject.Query.Describe();

    internal static string Shown(ScreenshotContext store, string file)
    {
        var relative = Path.GetRelativePath(store.ProjectRoot, file);
        return relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative)
            ? file
            : relative.Replace(Path.DirectorySeparatorChar, '/');
    }

    private static RgbaImage? ReadStored(Run run, bool replacing)
    {
        byte[] png;
        try
        {
            png = System.IO.File.ReadAllBytes(run.File);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                run.Api
                    + " could not read the stored screenshot "
                    + run.Shown
                    + " as a PNG; delete it or run with E2E_UPDATE_SNAPSHOTS=1",
                ex
            );
        }

        try
        {
            return ImageOps.DecodePng(png);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            if (replacing)
            {
                return null;
            }

            throw new TestException(
                "INVALID_ARGUMENT",
                run.Api
                    + " could not read the stored screenshot "
                    + run.Shown
                    + " as a PNG; delete it or run with E2E_UPDATE_SNAPSHOTS=1",
                ex
            );
        }
    }

    // --- polling ---

    /// <summary>
    /// Captures until the screen matches the stored screenshot, or, with none stored or update on, until it holds
    /// still: two captures in a row the same within the call's tolerance. Returns the screen that held still, to
    /// keep; null when it matched.
    /// </summary>
    private static async Task<RgbaImage?> MatchOrSettleAsync(
        Run run,
        Locator? subject,
        RgbaImage? expected,
        Deadline deadline,
        CancellationToken token
    )
    {
        var settles = expected is null || run.Store.Update;
        // The newest capture with pixels, and why the newest without had none: a read the deadline cut short can
        // come back empty, and must not hide what the screen showed before it.
        RgbaImage? latest = null;
        ImageComparison? latestComparison = null;
        string? missing = null;
        string? latestMoved = null;
        string? moved = null;
        RgbaImage? previous = null;
        (RgbaImage, RgbaImage)? unsettled = null;
        RgbaImage? settled = null;
        var captures = 0;
        await PollAsync(
                run,
                deadline,
                token,
                async () =>
                {
                    var capture = await run.Capture(token).ConfigureAwait(false);
                    if (capture.Image is null)
                    {
                        missing = capture.Missing;
                        return null;
                    }

                    captures++;
                    var current = capture.Image;
                    var comparison = expected is null
                        ? null
                        : ImageOps.CompareImages(expected, current, run.Call.Tolerance);
                    latest = current;
                    latestComparison = comparison;
                    latestMoved = capture.Moved;
                    if (comparison is ImageComparison.Match)
                    {
                        return true;
                    }

                    if (!settles)
                    {
                        return false;
                    }

                    var before = previous;
                    previous = current;
                    if (before is null)
                    {
                        return false;
                    }

                    if (ImageOps.CompareImages(before, current, run.Call.Tolerance) is ImageComparison.Match)
                    {
                        settled = current;
                        return true;
                    }

                    unsettled = (before, current);
                    moved = capture.Moved;
                    return false;
                },
                cause =>
                {
                    if (latest is null)
                    {
                        return Failure(
                            run,
                            subject,
                            missing
                                ?? (
                                    cause is null
                                        ? "no screenshot was taken"
                                        : "the last screenshot ran past the timeout"
                                ),
                            "no screenshot",
                            cause
                        );
                    }

                    if (
                        !settles
                        && expected is not null
                        && latestComparison is { } comparison and not ImageComparison.Match
                    )
                    {
                        return Mismatch(run, subject, expected, latest, comparison, latestMoved, cause);
                    }

                    var images = new List<string>();
                    if (unsettled is var (first, second))
                    {
                        if (
                            ImageOps.CompareImages(first, second, new ImageTolerance(0, null, null))
                            is ImageComparison.Pixels pixels
                        )
                        {
                            images.Add("diff: " + Attach(run, run.Call.Stem + "-diff", pixels.Diff));
                        }

                        images.Add("previous: " + Attach(run, run.Call.Stem + "-previous", first));
                        images.Add("actual: " + Attach(run, run.Call.Stem + "-actual", second));
                    }

                    var message =
                        captures < 2
                            ? "took "
                                + Number(captures)
                                + " screenshot"
                                + (captures == 1 ? "" : "s")
                                + " before the timeout and needs two the same; give it a longer timeout"
                            : "the screen never held still: no two of "
                                + Number(captures)
                                + " screenshots in a row were the same"
                                + (moved is null ? "" : "; " + moved);
                    return Failure(
                        run,
                        subject,
                        string.Join('\n', new[] { message }.Concat(images)),
                        "no stable screenshot",
                        cause
                    );
                },
                negated: false
            )
            .ConfigureAwait(false);
        return settled;
    }

    /// <summary><c>.Not</c>: waits for the screen to differ from the stored screenshot, which must exist.</summary>
    private static async Task ExpectDifferentAsync(
        Run run,
        Locator? subject,
        RgbaImage? expected,
        Deadline deadline,
        CancellationToken token
    )
    {
        if (expected is null)
        {
            throw Failure(
                run,
                subject,
                "no stored screenshot at " + run.Shown + " to differ from",
                "no stored screenshot"
            );
        }

        var compared = false;
        string? missing = null;
        await PollAsync(
                run,
                deadline,
                token,
                async () =>
                {
                    var capture = await run.Capture(token).ConfigureAwait(false);
                    if (capture.Image is null)
                    {
                        missing = capture.Missing;
                        return null;
                    }

                    compared = true;
                    return ImageOps.CompareImages(expected, capture.Image, run.Call.Tolerance) is ImageComparison.Match;
                },
                cause =>
                    compared
                        ? Failure(run, subject, "the screen still matches " + run.Shown, "matching", cause)
                        : Failure(
                            run,
                            subject,
                            missing
                                ?? (
                                    cause is null
                                        ? "no screenshot was taken"
                                        : "the last screenshot ran past the timeout"
                                ),
                            "no screenshot",
                            cause
                        ),
                negated: true
            )
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Polls the capture for a call (see <see cref="Time.PollReadsAsync"/>).
    /// <paramref name="evaluate"/> returns null when the condition cannot be evaluated yet.
    /// </summary>
    private static Task PollAsync(
        Run run,
        Deadline deadline,
        CancellationToken token,
        Func<Task<bool?>> evaluate,
        Func<Exception?, Exception> onTimeout,
        bool negated
    ) =>
        Time.PollReadsAsync(
            new PollReadsOptions
            {
                Deadline = deadline,
                Reads = run.Reads,
                Clock = run.Screen.Clock,
                Token = token,
                Negated = negated,
                Evaluate = _ => evaluate(),
                OnTimeout = onTimeout,
            }
        );

    // --- keeping ---

    /// <summary>
    /// Keeps a screen that held still. With nothing stored and no update, the call fails either way: locally the
    /// screenshot is written for review; in CI it is only attached, under the path it belongs at, since a CI
    /// checkout is thrown away and a retry must not pass against what its first attempt wrote.
    /// </summary>
    private static async Task KeepAsync(Run run, Locator? subject, RgbaImage? expected, RgbaImage settled)
    {
        var store = run.Store;
        if (expected is null && !store.Update && store.Ci)
        {
            var kept = Attach(
                run,
                Path.Combine("snapshots", Path.IsPathRooted(run.Shown) ? Path.GetFileName(run.File) : run.Shown),
                settled
            );
            throw Failure(
                run,
                subject,
                "no stored screenshot at "
                    + run.Shown
                    + ", and CI writes none without E2E_UPDATE_SNAPSHOTS=1; commit this run's there\nactual: "
                    + kept,
                "no stored screenshot"
            );
        }

        Directory.CreateDirectory(Path.GetDirectoryName(run.File)!);
        await AtomicWrite.WriteFileAtomicAsync(run.File, ImageOps.EncodePng(settled)).ConfigureAwait(false);
        store.MarkWritten(run.File);
        if (expected is null && !store.Update)
        {
            throw Failure(
                run,
                subject,
                "no stored screenshot at "
                    + run.Shown
                    + "; wrote this run's there. Look at it, commit it, and run again",
                "no stored screenshot"
            );
        }
    }

    /// <summary>The failure of a comparison that never matched, the diff, actual, and stored images attached and named in the message.</summary>
    private static TestException Mismatch(
        Run run,
        Locator? subject,
        RgbaImage expected,
        RgbaImage actual,
        ImageComparison comparison,
        string? moved,
        Exception? cause
    )
    {
        var stem = run.Call.Stem;
        var images = new List<string>();
        if (comparison is ImageComparison.Pixels pixels)
        {
            images.Add("diff: " + Attach(run, stem + "-diff", pixels.Diff));
        }

        images.Add("actual: " + Attach(run, stem + "-actual", actual));
        images.Add("expected: " + Attach(run, stem + "-expected", expected));
        var observed = comparison is ImageComparison.SizeMismatch size
            ? "a "
                + Number(size.Actual.Width)
                + "x"
                + Number(size.Actual.Height)
                + " screenshot where "
                + run.Shown
                + " is "
                + Number(size.Expected.Width)
                + "x"
                + Number(size.Expected.Height)
            : Number(((ImageComparison.Pixels)comparison).DiffPixels)
                + " pixels ("
                + FormatRatio(((ImageComparison.Pixels)comparison).Ratio)
                + " of the image) differ from "
                + run.Shown;
        return Failure(
            run,
            subject,
            string.Join(
                '\n',
                new[] { observed + "; " + (moved ?? "run with E2E_UPDATE_SNAPSHOTS=1 to keep this run's") }.Concat(
                    images
                )
            ),
            observed,
            cause
        );
    }

    /// <summary>An assertion failure naming the stored screenshot.</summary>
    private static TestException Failure(
        Run run,
        Locator? subject,
        string message,
        string observed,
        Exception? cause = null
    )
    {
        var text =
            ExpectHeading.WithMessage(run.Message, "expect(" + Subject(subject) + ")." + run.Api + " failed")
            + "\n"
            + message;
        return ErrorRedaction.Failure(
            "ASSERTION_FAILED",
            text,
            cause,
            run.Screen.Redact,
            new ErrorDetails { Expected = run.Shown, Observed = observed }
        );
    }

    /// <summary>A share as a percentage with two significant digits at most: <c>0.04%</c>, <c>12%</c>.</summary>
    private static string FormatRatio(double ratio) =>
        double.Parse((ratio * 100).ToString("G2", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture)
            .ToString("0.################", CultureInfo.InvariantCulture) + "%";

    /// <summary>
    /// Writes an image into the attempt's results, at <c>screenshots/&lt;name&gt;.png</c> (or at <paramref name="name"/>
    /// itself when it ends in <c>.png</c>). Returns its path as a failure names it: relative to the project root.
    /// </summary>
    private static string Attach(Run run, string name, RgbaImage image)
    {
        var relative = name.EndsWith(".png", StringComparison.Ordinal)
            ? name
            : Path.Combine("screenshots", name + ".png");
        // A name an earlier attach took gets a number, so the image another artifact points to is never overwritten.
        var taken = ArtifactPaths.WriteNumberedArtifact(
            run.Store.ResultsDirectory,
            relative,
            ImageOps.EncodePng(image)
        );
        var absolute = Path.Combine(run.Store.ResultsDirectory, taken);
        return Shown(run.Store, absolute);
    }

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
}

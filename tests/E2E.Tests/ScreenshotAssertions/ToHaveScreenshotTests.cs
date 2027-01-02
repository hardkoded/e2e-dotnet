// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Internal;

namespace E2E.Tests.ScreenshotAssertions;

/// <summary>
/// <c>ToHaveScreenshotAsync</c> through a session over a fake engine, so what is tested is the engine-neutral
/// path: pixels from the engine, scaled to the viewport, cut to a locator's box, masked, compared against the
/// PNG stored beside the test file, and rewritten under update. Ported from upstream's
/// <c>screenshot-assertions.test.ts</c>. The port polls every 100 ms like upstream, so the timings of the two capture-timeout tests are
/// upstream's. Not ported: "reports the mismatch it saw when a later capture comes back without pixels" (an engine returns a PNG or
/// fails), "refuses a screen scoped to a frame" (the port has no <c>browser.frameLocator</c>), and these cases of the invalid-argument
/// table, which the types forbid: an unknown option, a <c>fullPage</c> that is not a boolean, <c>maskRegions</c> that are not an array,
/// a mask region that is a locator, and a mask region with an unknown key. The locator clip of the refusal test goes through
/// <c>ScreenshotAssertion</c> directly, since a locator's <c>ScreenshotOptions</c> has no <c>Clip</c> to pass. The first test is renamed
/// because the port has no step to attach images to.
/// </summary>
public sealed class ToHaveScreenshotTests
{
    private static readonly string Suffix = ScreenProject.Suffix;

    private static readonly TimeSpan OneSecond = TimeSpan.FromSeconds(1);

    private static ScreenshotOptions Quick => new() { Timeout = OneSecond };

    private static RgbaImage ReadPng(string file) => ImageOps.DecodePng(File.ReadAllBytes(file));

    private static (byte R, byte G, byte B) PixelAt(RgbaImage image, int x, int y)
    {
        var at = ((y * image.Width) + x) * 4;
        return (image.Data[at], image.Data[at + 1], image.Data[at + 2]);
    }

    private static int CountColor(RgbaImage image, (byte R, byte G, byte B) color)
    {
        var count = 0;
        for (var at = 0; at < image.Data.Length; at += 4)
        {
            if ((image.Data[at], image.Data[at + 1], image.Data[at + 2]) == color)
            {
                count++;
            }
        }

        return count;
    }

    private static Task Home(Screen screen) => Expect.That(screen).ToHaveScreenshotAsync("home.png", Quick);

    private static int ButtonPixels => (int)(ScreenEngine.Button.Width * ScreenEngine.Button.Height);

    [Fact]
    public async Task Writes_a_missing_screenshot_and_fails_passes_against_it_next_run_fails_with_the_stored_actual_and_diff_images_once_the_screen_changes_and_rewrites_it_under_update_with_the_images_on_disk_in_place_of_a_step()
    {
        var engine = new ScreenEngine();
        using var project = new ScreenProject(engine);
        var stored = Path.Combine(project.Snapshots("home"), "home" + Suffix + ".png");

        var first = await project.RunAsync("home", "home", Home);
        Assert.Equal("ASSERTION_FAILED", first?.Code);
        Assert.Contains(
            "no stored screenshot at tests/home.e2e.ts-snapshots/home" + Suffix + ".png",
            first!.Message,
            StringComparison.Ordinal
        );
        Assert.True(File.Exists(stored));
        Assert.True(engine.Captures > 0);
        Assert.NotEmpty(engine.Asked);
        Assert.All(engine.Asked, asked => Assert.True(asked.Comparable));

        Assert.Null(await project.RunAsync("home", "home", Home));

        engine.Current = () => ScreenEngine.Shot(ScreenEngine.White, ScreenEngine.Red);
        var third = await project.RunAsync("home", "home", Home);
        Assert.Equal("ASSERTION_FAILED", third?.Code);
        Assert.Contains(ButtonPixels + " pixels", third!.Message, StringComparison.Ordinal);
        Assert.Contains(
            "differ from tests/home.e2e.ts-snapshots/home" + Suffix + ".png",
            third.Message,
            StringComparison.Ordinal
        );
        Assert.Equal("tests/home.e2e.ts-snapshots/home" + Suffix + ".png", third.Details?.Expected);
        var results = project.ResultsOf("home");
        foreach (var label in new[] { "diff", "actual", "expected" })
        {
            var file = Path.Combine(results, "screenshots", "home-" + label + ".png");
            Assert.True(File.Exists(file));
            Assert.Contains(
                "\n"
                    + label
                    + ": "
                    + Path.GetRelativePath(project.Directory, file).Replace(Path.DirectorySeparatorChar, '/'),
                third.Message,
                StringComparison.Ordinal
            );
        }

        Assert.Null(await project.RunAsync("home", "home", Home, update: true));
        Assert.Equal(
            ScreenEngine.Red,
            PixelAt(ReadPng(stored), (int)ScreenEngine.Button.X, (int)ScreenEngine.Button.Y)
        );
        Assert.Null(await project.RunAsync("home", "home", Home));
    }

    [Fact]
    public async Task Keeps_screenshots_at_one_image_pixel_per_viewport_pixel_cuts_a_locator_to_its_box_paints_masks_and_names_an_unnamed_call_after_the_test()
    {
        var engine = new ScreenEngine { Current = () => ScreenEngine.Shot(ScreenEngine.White, ScreenEngine.Blue, 2) };
        using var project = new ScreenProject(engine);

        async Task Body(Screen screen)
        {
            await Expect
                .That(screen)
                .ToHaveScreenshotAsync(
                    "full",
                    new ScreenshotOptions { Mask = [screen.GetByTestId("clock")], MaskColor = "#00ff00" }
                );
            await Expect.That(screen.GetByRole("button")).ToHaveScreenshotAsync();
            await Expect.That(screen.GetByRole("button")).ToHaveScreenshotAsync();
        }

        var directory = project.Snapshots("crop");
        await project.RunAsync("crop", "crops and masks", Body);
        var full = ReadPng(Path.Combine(directory, "full" + Suffix + ".png"));
        Assert.Equal((ScreenEngine.Width, ScreenEngine.Height), (full.Width, full.Height));
        Assert.Equal((0, 255, 0), PixelAt(full, 310, 15));
        // The first run stops at the first missing screenshot; two more write the button's two.
        await project.RunAsync("crop", "crops and masks", Body);
        await project.RunAsync("crop", "crops and masks", Body);
        foreach (var name in new[] { "crops-and-masks-1" + Suffix + ".png", "crops-and-masks-2" + Suffix + ".png" })
        {
            var button = ReadPng(Path.Combine(directory, name));
            Assert.Equal(
                ((int)ScreenEngine.Button.Width, (int)ScreenEngine.Button.Height),
                (button.Width, button.Height)
            );
            Assert.Equal(ScreenEngine.Blue, PixelAt(button, 0, 0));
        }

        Assert.Null(await project.RunAsync("crop", "crops and masks", Body));
    }

    [Fact]
    public async Task Tolerates_the_differences_its_options_allow_and_not_passes_on_a_screen_that_differs()
    {
        var engine = new ScreenEngine();
        using var project = new ScreenProject(engine);
        static async Task Body(Screen screen)
        {
            await Expect
                .That(screen)
                .ToHaveScreenshotAsync("home", new ScreenshotOptions { MaxDiffPixels = 800, Timeout = TimeSpan.Zero });
            await Expect
                .That(screen)
                .ToHaveScreenshotAsync(
                    "home",
                    new ScreenshotOptions { MaxDiffPixelRatio = 0.001, Timeout = OneSecond }
                );
            await Expect.That(screen).Not.ToHaveScreenshotAsync("home", Quick);
        }

        await project.RunAsync("tolerant", "tolerant", Body);
        engine.Current = () => ScreenEngine.Shot(ScreenEngine.White, ScreenEngine.Red);
        Assert.Null(await project.RunAsync("tolerant", "tolerant", Body));
    }

    [Fact]
    public async Task Starts_every_call_from_the_config_tolerance_and_a_call_that_sets_a_pixel_budget_uses_its_own()
    {
        var engine = new ScreenEngine();
        using var project = new ScreenProject(engine);
        var pixels = ButtonPixels;
        var all = (int)(ScreenEngine.Width * ScreenEngine.Height);
        Func<Screen, Task>[] bodies =
        [
            screen => Expect.That(screen).ToHaveScreenshotAsync("home", Quick),
            screen =>
                Expect
                    .That(screen)
                    .ToHaveScreenshotAsync("home", new ScreenshotOptions { MaxDiffPixels = 0, Timeout = OneSecond }),
            screen =>
                Expect
                    .That(screen)
                    .ToHaveScreenshotAsync(
                        "home",
                        new ScreenshotOptions { MaxDiffPixelRatio = 0, Timeout = OneSecond }
                    ),
            screen =>
                Expect
                    .That(screen)
                    .ToHaveScreenshotAsync(
                        "home",
                        new ScreenshotOptions { MaxDiffPixels = pixels, Timeout = OneSecond }
                    ),
        ];

        // The first run writes the stored screenshot.
        await project.RunAsync("tolerant", "writes", bodies[0], update: true);
        engine.Current = () => ScreenEngine.Shot(ScreenEngine.White, ScreenEngine.Red);

        // Which of the four tests pass under a config tolerance.
        async Task<bool[]> Passes(string toHaveScreenshot)
        {
            var config = "{ \"expect\": { \"toHaveScreenshot\": " + toHaveScreenshot + " } }";
            var results = new List<bool>();
            foreach (var body in bodies)
            {
                results.Add(await project.RunAsync("tolerant", "from the config", body, config: config) is null);
            }

            return [.. results];
        }

        Assert.Equal(new[] { false, false, false, true }, await Passes("{}"));
        // A call that sets either budget uses neither of the config's.
        Assert.Equal(new[] { true, false, false, true }, await Passes("{ \"maxDiffPixels\": " + pixels + " }"));
        Assert.Equal(
            new[] { true, false, false, true },
            await Passes(
                "{ \"maxDiffPixelRatio\": "
                    + ((double)pixels / all).ToString("R", System.Globalization.CultureInfo.InvariantCulture)
                    + " }"
            )
        );
        Assert.Equal(new[] { false, false, false, true }, await Passes("{ \"maxDiffPixelRatio\": 0 }"));
        Assert.Equal(
            new[] { false, false, false, true },
            await Passes(
                "{ \"maxDiffPixels\": "
                    + pixels
                    + ", \"maxDiffPixelRatio\": "
                    + ((double)(pixels - 1) / all).ToString("R", System.Globalization.CultureInfo.InvariantCulture)
                    + " }"
            )
        );
        // No call sets a threshold, so every one takes the config's, under which no pixel differs.
        Assert.Equal(new[] { true, true, true, true }, await Passes("{ \"threshold\": 1 }"));
    }

    [Fact]
    public async Task Fails_on_a_screen_that_never_holds_still_with_the_last_two_screenshots_and_their_diff_attached()
    {
        var frame = 0;
        var engine = new ScreenEngine
        {
            Current = () =>
                ScreenEngine.Shot(ScreenEngine.White, ++frame % 2 == 0 ? ScreenEngine.Blue : ScreenEngine.Red),
        };
        using var project = new ScreenProject(engine);
        var error = await project.RunAsync("home", "home", Home);
        Assert.Equal("ASSERTION_FAILED", error?.Code);
        Assert.Contains("never held still", error!.Message, StringComparison.Ordinal);
        foreach (var name in new[] { "home-previous.png", "home-actual.png", "home-diff.png" })
        {
            Assert.True(File.Exists(Path.Combine(project.ResultsOf("home"), "screenshots", name)));
        }

        Assert.False(Directory.Exists(project.Snapshots("home")));
    }

    [Fact]
    public async Task Names_a_match_or_mask_that_moved_between_screenshots_and_fails_a_match_that_never_held_still_in_view_without_a_scroll_error()
    {
        var shift = 0;
        var statusReads = 0;
        static SemanticNode Node(string id, BoundingBox rect, bool hidden = false) =>
            new(new NodeRef(id, ""), Role: id, Name: id, States: new SemanticNodeStates(Hidden: hidden), Rect: rect);
        var engine = new ScreenEngine
        {
            LocateNodes = expression =>
            {
                var described = expression.Describe();
                if (described.Contains("\"region\"", StringComparison.Ordinal))
                {
                    return [Node("region", new BoundingBox(90 + (shift / 40d), 40, 100, 50))];
                }

                if (described.Contains("\"image\"", StringComparison.Ordinal))
                {
                    return [Node("image", new BoundingBox(110 + shift, 55, 10, 10))];
                }

                if (described.Contains("\"status\"", StringComparison.Ordinal))
                {
                    statusReads++;
                    return [Node("status", new BoundingBox(300 + shift, 10, 50, 10), statusReads == 1)];
                }

                var button = described.Contains("\"button\"", StringComparison.Ordinal);
                var rect = button ? ScreenEngine.Button : new BoundingBox(300, 10, 50, 10);
                return [Node(button ? "button" : "clock", rect with { X = rect.X + shift })];
            },
            OnObservePixels = () => shift = 4 - shift,
            OnPerform = async (node, action, call) =>
            {
                if (action is not LocatorAction.ScrollIntoView)
                {
                    return;
                }

                if (node.Id == "status")
                {
                    await Task.Delay(call.Timeout);
                }

                if (node.Id is "clock" or "status")
                {
                    throw new EngineException(
                        EngineErrorCodes.NotActionable,
                        "the element cannot be scrolled into view: it is still moving",
                        retryable: false
                    );
                }
            },
        };
        using var project = new ScreenProject(engine);

        Task<E2EException?> MovingAsync(string title, Func<Screen, Task> body, bool newRun = true) =>
            project.RunAsync("moving", title, body, newRun: newRun);

        var movingMask = await MovingAsync("moving mask", screen =>
            Expect
                .That(screen)
                .ToHaveScreenshotAsync(
                    "masked",
                    new ScreenshotOptions { Mask = [screen.GetByTestId("clock")], Timeout = OneSecond }
                )
        );
        Assert.Equal("ASSERTION_FAILED", movingMask?.Code);
        Assert.Contains("never held still: no two of", movingMask!.Message, StringComparison.Ordinal);
        Assert.Contains(
            "the mask getByTestId(\"clock\") moved between the last two screenshots",
            movingMask.Message,
            StringComparison.Ordinal
        );

        var movingMatch = await MovingAsync("moving match", screen =>
            Expect.That(screen.GetByRole("button")).ToHaveScreenshotAsync("button", Quick)
        );
        Assert.Contains(
            "getByRole(\"button\") moved between the last two screenshots",
            movingMatch!.Message,
            StringComparison.Ordinal
        );

        var unscrollable = await MovingAsync("unscrollable match", screen =>
            Expect.That(screen.GetByTestId("clock")).ToHaveScreenshotAsync("clock", Quick)
        );
        Assert.Equal("ASSERTION_FAILED", unscrollable?.Code);
        Assert.Contains(
            "getByTestId(\"clock\") cannot be cropped: the element cannot be scrolled into view: it is still moving",
            unscrollable!.Message,
            StringComparison.Ordinal
        );

        var shownWhileMoving = await MovingAsync("match shown while moving", screen =>
            Expect.That(screen.GetByRole("status")).ToHaveScreenshotAsync("status", Quick)
        );
        Assert.Contains(
            "getByRole(\"status\") cannot be cropped: the element cannot be scrolled into view: it is still moving",
            shownWhileMoving!.Message,
            StringComparison.Ordinal
        );

        var movingMaskInCrop = await MovingAsync("moving mask in a still crop", screen =>
            Expect
                .That(screen.GetByRole("region"))
                .ToHaveScreenshotAsync(
                    "region",
                    new ScreenshotOptions { Mask = [screen.GetByRole("img")], Timeout = OneSecond }
                )
        );
        Assert.Contains(
            "the mask getByRole(\"image\") moved between the last two screenshots",
            movingMaskInCrop!.Message,
            StringComparison.Ordinal
        );

        var stored = project.Snapshots("moving");
        Assert.False(Directory.Exists(stored));

        Directory.CreateDirectory(stored);
        await File.WriteAllBytesAsync(
            Path.Combine(stored, "masked" + Suffix + ".png"),
            ScreenEngine.Shot(ScreenEngine.White, ScreenEngine.Blue).Png
        );
        var compared = await MovingAsync("moving mask", screen =>
            Expect
                .That(screen)
                .ToHaveScreenshotAsync(
                    "masked",
                    new ScreenshotOptions { Mask = [screen.GetByTestId("clock")], Timeout = OneSecond }
                )
        );
        Assert.Contains(
            "differ from tests/moving.e2e.ts-snapshots/masked"
                + Suffix
                + ".png; the mask getByTestId(\"clock\") moved between the last two screenshots",
            compared!.Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Stores_a_screenshot_of_a_screen_with_a_secure_field_after_a_secret_fill()
    {
        var plain = new ScreenEngine { WithSecureField = true };
        using var filled = new ScreenProject(plain);
        var afterFill = await filled.RunAsync("fill", "after a fill", async screen =>
        {
            await screen.GetByRole("button").FillAsync(Secret.Create("token", "a-very-secret-token"));
            await Expect.That(screen).ToHaveScreenshotAsync("home");
        });
        Assert.Equal("ASSERTION_FAILED", afterFill?.Code);
        Assert.Contains(
            "no stored screenshot at tests/fill.e2e.ts-snapshots/home" + Suffix + ".png",
            afterFill!.Message,
            StringComparison.Ordinal
        );
        Assert.True(File.Exists(Path.Combine(filled.Snapshots("fill"), "home" + Suffix + ".png")));
    }

    [Fact]
    public async Task Keeps_waiting_for_a_screenshot_the_engine_did_not_take_on_a_screen_with_a_secure_field()
    {
        var engine = new ScreenEngine { WithSecureField = true, Current = () => null };
        using var project = new ScreenProject(engine);
        var error = await project.RunAsync("home", "home", Home);
        Assert.Equal("ASSERTION_FAILED", error?.Code);
        Assert.Contains("the engine returned no screenshot", error!.Message, StringComparison.Ordinal);
        Assert.True(engine.Captures > 1);
    }

    [Fact]
    public async Task Writes_a_missing_screenshot_and_passes_under_update()
    {
        using var project = new ScreenProject(new ScreenEngine());
        Assert.Null(await project.RunAsync("home", "home", Home, update: true));
        Assert.True(File.Exists(Path.Combine(project.Snapshots("home"), "home" + Suffix + ".png")));
    }

    [Fact]
    public async Task Replaces_a_stored_screenshot_that_is_not_a_PNG_under_update()
    {
        using var project = new ScreenProject(new ScreenEngine());
        var stored = Path.Combine(project.Snapshots("home"), "home" + Suffix + ".png");
        Directory.CreateDirectory(Path.GetDirectoryName(stored)!);
        File.WriteAllText(stored, "version https://git-lfs.github.com/spec/v1\noid sha256:abc\nsize 123\n");
        var result = await project.RunAsync("home", "home", Home, update: true);
        Assert.Null(result);
        Assert.Equal(ScreenEngine.Width, ReadPng(stored).Width);
    }

    [Fact]
    public async Task Never_passes_a_retry_against_the_screenshot_its_first_attempt_wrote_and_in_CI_writes_none_into_the_project_attaching_it_under_the_path_it_belongs_at()
    {
        using var local = new ScreenProject(new ScreenEngine());
        var first = await local.RunAsync("home", "home", Home);
        var retry = await local.RunAsync("home", "home", Home, attempt: 2, newRun: false);
        Assert.Contains("wrote this run's there", first!.Message, StringComparison.Ordinal);
        Assert.Contains("written earlier in this run", retry!.Message, StringComparison.Ordinal);

        using var ci = new ScreenProject(new ScreenEngine());
        await ci.RunAsync("home", "home", Home, ci: true);
        var second = await ci.RunAsync("home", "home", Home, ci: true, attempt: 2, newRun: false);
        Assert.False(Directory.Exists(ci.Snapshots("home")));
        Assert.Contains("CI writes none", second!.Message, StringComparison.Ordinal);
        var kept = Path.Combine(
            ci.ResultsOf("home", 2),
            "snapshots",
            "tests",
            "home.e2e.ts-snapshots",
            "home" + Suffix + ".png"
        );
        Assert.Contains(
            "\nactual: " + Path.GetRelativePath(ci.Directory, kept).Replace(Path.DirectorySeparatorChar, '/'),
            second.Message,
            StringComparison.Ordinal
        );
        Assert.Equal(ScreenEngine.Width, ReadPng(kept).Width);
    }

    /// <summary>
    /// Partial: the port has no test-file loader, so the config's <c>tests</c> globs (<c>tests/**/*.e2e.ts</c>, <c>*.e2e.ts</c>) do not find the two
    /// files; each is an <see cref="InMemoryTest.File"/> run through <c>Runner.RunAsync</c>, with the caller files written on disk (e2e-inc/e2e-dotnet#3020).
    /// </summary>
    [Fact]
    public async Task Partial_Keeps_stored_screenshots_where_snapshotPathTemplate_puts_them_with_no_empty_segment_for_a_test_file_at_the_root_of_its_directory()
    {
        using var project = new ScreenProject(new ScreenEngine());
        var home = project.WriteTestFile("tests", "home.e2e.ts");
        var root = project.WriteTestFile("", "root.e2e.ts");

        async Task<RunOutcome> RunBothAsync() =>
            await ProjectFixture.RunProjectAsync(
                project,
                """
                { "snapshotPathTemplate": "__screenshots__/{testFileDir}/{testFileName}/{arg}-{target}{ext}",
                  "targets": [{ "name": "fake", "platform": "web", "app": { "url": "https://screen.test" } }] }
                """,
                [("tests/home.e2e.ts", home), ("root.e2e.ts", root)]
            );

        var outcome = await RunBothAsync();
        var errors = outcome.Report.Run.Results.Select(result => result.Attempts[^1].Error?.Message ?? "").ToList();
        Assert.Contains(errors, message =>
            message.Contains(
                "no stored screenshot at __screenshots__/tests/home.e2e.ts/home-fake.png",
                StringComparison.Ordinal
            )
        );
        Assert.Contains(errors, message =>
            message.Contains(
                "no stored screenshot at __screenshots__/root.e2e.ts/home-fake.png",
                StringComparison.Ordinal
            )
        );
        Assert.True(
            File.Exists(Path.Combine(project.Directory, "__screenshots__", "tests", "home.e2e.ts", "home-fake.png"))
        );
        Assert.True(File.Exists(Path.Combine(project.Directory, "__screenshots__", "root.e2e.ts", "home-fake.png")));
        Assert.False(Directory.Exists(Path.Combine(project.Directory, "tests", "home.e2e.ts-snapshots")));

        var second = await RunBothAsync();
        Assert.All(second.Report.Run.Results, result => Assert.Null(result.Attempts[^1].Error));
        Assert.Equal(2, second.Report.Run.Results.Count);
    }

    [Fact]
    public async Task Paints_a_mask_at_the_right_place_inside_a_locators_box()
    {
        using var project = new ScreenProject(new ScreenEngine());
        await project.RunAsync("mask", "masked button", screen =>
            Expect
                .That(screen.GetByRole("button"))
                .ToHaveScreenshotAsync(
                    "button",
                    new ScreenshotOptions { Mask = [screen.GetByRole("button")], MaskColor = "#00ff00" }
                )
        );
        var button = ReadPng(Path.Combine(project.Snapshots("mask"), "button" + Suffix + ".png"));
        Assert.Equal(((int)ScreenEngine.Button.Width, (int)ScreenEngine.Button.Height), (button.Width, button.Height));
        Assert.Equal((0, 255, 0), PixelAt(button, 0, 0));
    }

    [Fact]
    public async Task Cuts_the_screen_to_a_clip_the_masks_painted_where_they_fall_inside_it_over_a_hidden_matchs_box_too_on_a_DOM_engine_only_and_never_over_one_inside_a_frame()
    {
        static ScreenEngine Engine(bool domClasses) =>
            new()
            {
                DomClasses = domClasses,
                ClockHidden = true,
                Current = () => ScreenEngine.Shot(ScreenEngine.White, ScreenEngine.Blue, 2),
            };
        static Task Capture(Screen screen, string name, Locator mask) =>
            Expect
                .That(screen)
                .ToHaveScreenshotAsync(
                    name,
                    new ScreenScreenshotOptions
                    {
                        Clip = new ScreenshotClip(90, 0, 300, 100),
                        Mask = [mask],
                        MaskColor = "#00ff00",
                    }
                );

        using var project = new ScreenProject(Engine(domClasses: true));
        using var native = new ScreenProject(Engine(domClasses: false));
        await project.RunAsync("clip", "clipped", screen => Capture(screen, "top", screen.GetByTestId("clock")));
        await project.RunAsync("framed", "framed", screen => Capture(
                screen,
                "framed",
                E2E.Engine.EngineExtend.CustomLocator(
                    screen,
                    new LocatorExpression
                    {
                        Kind = "custom",
                        Type = "frame",
                        CustomValue = "iframe",
                        Source = screen.GetByTestId("clock").Query,
                    }
                )
            ));
        await native.RunAsync("clip", "clipped", screen => Capture(screen, "top", screen.GetByTestId("clock")));

        var top = ReadPng(Path.Combine(project.Snapshots("clip"), "top" + Suffix + ".png"));
        Assert.Equal((300, 100), (top.Width, top.Height));
        Assert.Equal(ScreenEngine.Blue, PixelAt(top, (int)ScreenEngine.Button.X - 90, (int)ScreenEngine.Button.Y));
        Assert.Equal((0, 255, 0), PixelAt(top, 310 - 90, 15));
        Assert.Equal(ScreenEngine.White, PixelAt(top, 0, 0));
        var framed = ReadPng(Path.Combine(project.Snapshots("framed"), "framed" + Suffix + ".png"));
        Assert.Equal(ScreenEngine.White, PixelAt(framed, 310 - 90, 15));
        var nativeTop = ReadPng(Path.Combine(native.Snapshots("clip"), "top" + Suffix + ".png"));
        Assert.Equal(ScreenEngine.White, PixelAt(nativeTop, 310 - 90, 15));
    }

    [Fact]
    public async Task Paints_maskRegions_measured_from_the_viewport_into_a_clip_beside_locator_masks_and_keeps_the_rest_of_the_clip()
    {
        var engine = new ScreenEngine { Current = () => ScreenEngine.Shot(ScreenEngine.White, ScreenEngine.Blue, 2) };
        using var project = new ScreenProject(engine);
        static Task Regions(Screen screen) =>
            Expect
                .That(screen)
                .ToHaveScreenshotAsync(
                    "top",
                    new ScreenScreenshotOptions
                    {
                        Clip = new ScreenshotClip(90, 0, 300, 100),
                        Mask = [screen.GetByTestId("clock")],
                        MaskRegions =
                        [
                            new ScreenshotClip(120, 50, 20, 20),
                            new ScreenshotClip(80, 80, 20, 10),
                            new ScreenshotClip(600, 0, 10, 10),
                        ],
                        MaskColor = "#00ff00",
                    }
                );
        static Task Whole(Screen screen) =>
            Expect
                .That(screen)
                .ToHaveScreenshotAsync(
                    "whole",
                    new ScreenshotOptions { MaskRegions = [new ScreenshotClip(120, 50, 20, 20)], MaskColor = "#00ff00" }
                );
        static Task Button(Screen screen) =>
            Expect
                .That(screen.GetByRole("button"))
                .ToHaveScreenshotAsync(
                    "button",
                    new ScreenshotOptions
                    {
                        MaskRegions = [new ScreenshotClip(130, 60, 100, 100)],
                        MaskColor = "#00ff00",
                    }
                );
        (string Title, Func<Screen, Task> Body)[] tests =
        [
            ("regions", Regions),
            ("locator regions", Button),
            ("whole screen regions", Whole),
        ];

        foreach (var (title, body) in tests)
        {
            var first = await project.RunAsync("regions", title, body);
            Assert.Contains("no stored screenshot", first?.Message, StringComparison.Ordinal);
        }

        (byte, byte, byte) green = (0, 255, 0);
        var directory = project.Snapshots("regions");
        var top = ReadPng(Path.Combine(directory, "top" + Suffix + ".png"));
        Assert.Equal((300, 100), (top.Width, top.Height));
        Assert.Equal(ScreenEngine.Blue, PixelAt(top, 100 - 90, 50));
        Assert.Equal(ScreenEngine.Blue, PixelAt(top, 119 - 90, 69));
        Assert.Equal(green, PixelAt(top, 120 - 90, 50));
        Assert.Equal(green, PixelAt(top, 139 - 90, 69));
        Assert.Equal(ScreenEngine.White, PixelAt(top, 140 - 90, 60));
        Assert.Equal(ScreenEngine.White, PixelAt(top, 129 - 90, 70));
        Assert.Equal(green, PixelAt(top, 0, 80));
        Assert.Equal(green, PixelAt(top, 9, 89));
        Assert.Equal(ScreenEngine.White, PixelAt(top, 10, 85));
        Assert.Equal(ScreenEngine.White, PixelAt(top, 0, 79));
        Assert.Equal(green, PixelAt(top, 310 - 90, 15));
        Assert.Equal((20 * 20) + (10 * 10) + (50 * 10), CountColor(top, green));

        var whole = ReadPng(Path.Combine(directory, "whole" + Suffix + ".png"));
        Assert.Equal((ScreenEngine.Width, ScreenEngine.Height), (whole.Width, whole.Height));
        Assert.Equal(ScreenEngine.Blue, PixelAt(whole, 119, 50));
        Assert.Equal(green, PixelAt(whole, 120, 50));
        Assert.Equal(green, PixelAt(whole, 139, 69));
        Assert.Equal(20 * 20, CountColor(whole, green));

        var button = ReadPng(Path.Combine(directory, "button" + Suffix + ".png"));
        Assert.Equal(((int)ScreenEngine.Button.Width, (int)ScreenEngine.Button.Height), (button.Width, button.Height));
        Assert.Equal(ScreenEngine.Blue, PixelAt(button, 29, 19));
        Assert.Equal(ScreenEngine.Blue, PixelAt(button, 30, 9));
        Assert.Equal(green, PixelAt(button, 30, 10));
        Assert.Equal(green, PixelAt(button, 39, 19));
        Assert.Equal(10 * 10, CountColor(button, green));

        foreach (var (title, body) in tests)
        {
            Assert.Null(await project.RunAsync("regions", title, body));
        }
    }

    [Fact]
    public async Task Passes_when_only_pixels_under_maskRegions_change_and_paints_a_fractional_region_ending_on_a_half_pixel_tie_in_a_clip_where_it_falls_on_the_uncut_screen()
    {
        var engine = new ScreenEngine { Current = () => ScreenEngine.Shot(ScreenEngine.White, ScreenEngine.Blue, 2) };
        using var project = new ScreenProject(engine);
        var button = ScreenEngine.Button;
        Task Held(Screen screen) =>
            Expect
                .That(screen)
                .ToHaveScreenshotAsync(
                    "held",
                    new ScreenScreenshotOptions
                    {
                        Clip = new ScreenshotClip(90, 0, 300, 100),
                        MaskRegions =
                        [
                            new ScreenshotClip(button.X, button.Y, button.Width, button.Height),
                            new ScreenshotClip(92.3, 0, 0.2, 1),
                        ],
                        MaskColor = "#00ff00",
                    }
                );

        var first = await project.RunAsync("held", "held", Held);
        Assert.Contains("no stored screenshot", first?.Message, StringComparison.Ordinal);
        var held = ReadPng(Path.Combine(project.Snapshots("held"), "held" + Suffix + ".png"));
        Assert.Equal((0, 255, 0), PixelAt(held, 2, 0));
        Assert.Equal(ScreenEngine.White, PixelAt(held, 1, 0));
        Assert.Equal(ScreenEngine.White, PixelAt(held, 3, 0));
        Assert.Equal(ButtonPixels + 1, CountColor(held, (0, 255, 0)));

        engine.Current = () => ScreenEngine.Shot(ScreenEngine.White, ScreenEngine.Red, 2);
        Assert.Null(await project.RunAsync("held", "held", Held));
    }

    [Fact]
    public async Task Paints_maskRegions_on_a_whole_screen_at_one_image_pixel_per_CSS_pixel_with_no_clip_or_locator_mask()
    {
        var engine = new ScreenEngine();
        using var project = new ScreenProject(engine);
        var button = ScreenEngine.Button;
        Task Plain(Screen screen) =>
            Expect
                .That(screen)
                .ToHaveScreenshotAsync(
                    "plain",
                    new ScreenshotOptions
                    {
                        MaskRegions = [new ScreenshotClip(button.X, button.Y, button.Width, button.Height)],
                        MaskColor = "#00ff00",
                    }
                );

        var first = await project.RunAsync("plain", "plain", Plain);
        Assert.Contains("no stored screenshot", first?.Message, StringComparison.Ordinal);
        var plain = ReadPng(Path.Combine(project.Snapshots("plain"), "plain" + Suffix + ".png"));
        Assert.Equal((ScreenEngine.Width, ScreenEngine.Height), (plain.Width, plain.Height));
        Assert.Equal((0, 255, 0), PixelAt(plain, (int)button.X, (int)button.Y));
        Assert.Equal(ScreenEngine.White, PixelAt(plain, (int)button.X - 1, (int)button.Y));
        Assert.Equal(ButtonPixels, CountColor(plain, (0, 255, 0)));

        engine.Current = () => ScreenEngine.Shot(ScreenEngine.White, ScreenEngine.Red);
        Assert.Null(await project.RunAsync("plain", "plain", Plain));
    }

    [Fact]
    public async Task Measures_maskRegions_from_the_page_on_a_full_page_as_a_clip_is_not_moved_by_the_scroll()
    {
        var engine = new ScreenEngine
        {
            FullPage = true,
            Current = () => ScreenEngine.Page(ScreenEngine.Height * 3, 600),
        };
        using var project = new ScreenProject(engine);
        var first = await project.RunAsync("page-regions", "page regions", screen => Expect
                .That(screen)
                .ToHaveScreenshotAsync(
                    "page",
                    new ScreenScreenshotOptions
                    {
                        FullPage = true,
                        Clip = new ScreenshotClip(0, 500, 200, 200),
                        MaskRegions = [new ScreenshotClip(10, 600, 30, 40)],
                        MaskColor = "#00ff00",
                    }
                ));
        Assert.Contains("no stored screenshot", first?.Message, StringComparison.Ordinal);
        var page = ReadPng(Path.Combine(project.Snapshots("page-regions"), "page" + Suffix + ".png"));
        Assert.Equal((200, 200), (page.Width, page.Height));
        Assert.Equal((0, 255, 0), PixelAt(page, 10, 100));
        Assert.Equal((0, 255, 0), PixelAt(page, 39, 139));
        Assert.Equal(ScreenEngine.White, PixelAt(page, 10, 99));
        Assert.Equal(30 * 40, CountColor(page, (0, 255, 0)));
    }

    [Fact]
    public async Task Compares_the_whole_box_of_a_locator_taller_than_the_viewport_on_an_engine_that_captures_the_page_and_its_part_on_screen_elsewhere()
    {
        var tall = new BoundingBox(50, -200, 200, 800);
        var data = new byte[ScreenEngine.Width * 1200 * 4];
        for (var y = 0; y < 1200; y++)
        {
            for (var x = 0; x < ScreenEngine.Width; x++)
            {
                var (r, g, b) = x is >= 50 and < 250 && y is >= 100 and < 900 ? ScreenEngine.Blue : ScreenEngine.White;
                var at = ((y * ScreenEngine.Width) + x) * 4;
                (data[at], data[at + 1], data[at + 2], data[at + 3]) = (r, g, b, 255);
            }
        }

        var page = new EngineScreenshot(
            ImageOps.EncodePng(new RgbaImage(ScreenEngine.Width, 1200, data)),
            1,
            new Point(0, 300)
        );
        static Task Capture(Screen screen) =>
            Expect
                .That(screen.GetByRole("button"))
                .ToHaveScreenshotAsync(
                    "tall",
                    new ScreenshotOptions { MaskRegions = [new ScreenshotClip(60, 10, 20, 20)], MaskColor = "#00ff00" }
                );

        var whole = new ScreenEngine
        {
            ButtonRect = tall,
            FullPage = true,
            Current = () => page,
        };
        using var onPage = new ScreenProject(whole);
        await onPage.RunAsync("tall", "tall", Capture);
        var viewportOnly = new ScreenEngine { ButtonRect = tall };
        using var onScreen = new ScreenProject(viewportOnly);
        await onScreen.RunAsync("tall", "tall", Capture);

        var stored = ReadPng(Path.Combine(onPage.Snapshots("tall"), "tall" + Suffix + ".png"));
        Assert.Equal((200, 800), (stored.Width, stored.Height));
        Assert.Equal(ScreenEngine.Blue, PixelAt(stored, 0, 0));
        Assert.Equal(ScreenEngine.Blue, PixelAt(stored, 199, 799));
        Assert.Equal((0, 255, 0), PixelAt(stored, 10, 210));
        Assert.Equal(20 * 20, CountColor(stored, (0, 255, 0)));
        Assert.Contains(whole.Asked, options => options.FullPage);
        var part = ReadPng(Path.Combine(onScreen.Snapshots("tall"), "tall" + Suffix + ".png"));
        // The box starts 200 pixels above the viewport and ends 600 below its top.
        Assert.Equal((200, 600), (part.Width, part.Height));
        Assert.Equal((0, 255, 0), PixelAt(part, 10, 10));
        Assert.Equal(20 * 20, CountColor(part, (0, 255, 0)));
        Assert.Equal(2, viewportOnly.Asked.Count);
    }

    [Fact]
    public async Task Compares_the_whole_page_on_an_engine_that_captures_it_with_masks_moved_by_how_far_the_page_is_scrolled()
    {
        var engine = new ScreenEngine
        {
            FullPage = true,
            Current = () => ScreenEngine.Page(ScreenEngine.Height * 3, 600),
        };
        using var project = new ScreenProject(engine);
        static Task Capture(Screen screen) =>
            Expect
                .That(screen)
                .ToHaveScreenshotAsync(
                    "page",
                    new ScreenScreenshotOptions
                    {
                        FullPage = true,
                        Mask = [screen.GetByTestId("clock")],
                        MaskColor = "#00ff00",
                    }
                );
        await project.RunAsync("page", "page", async screen =>
        {
            await Capture(screen);
        });
        Assert.NotEmpty(engine.Asked);
        Assert.All(engine.Asked, options => Assert.True(options.FullPage && options.Pixels));
        var directory = project.Snapshots("page");
        var page = ReadPng(Path.Combine(directory, "page" + Suffix + ".png"));
        Assert.Equal((ScreenEngine.Width, ScreenEngine.Height * 3), (page.Width, page.Height));
        Assert.Equal((0, 255, 0), PixelAt(page, 310, 600 + 15));
        Assert.Equal(ScreenEngine.White, PixelAt(page, 310, 15));

        // The first run stops at the first missing screenshot; the next writes the clip, kept to the part on the page.
        // The same body runs again, so it compares "page" with the stored full-page screenshot before it captures "footer".
        await project.RunAsync("page", "page", async screen =>
        {
            await Capture(screen);
            await Expect
                .That(screen)
                .ToHaveScreenshotAsync(
                    "footer",
                    new ScreenScreenshotOptions
                    {
                        FullPage = true,
                        Clip = new ScreenshotClip(0, (ScreenEngine.Height * 3) - 100, 200, 500),
                    }
                );
        });
        var footer = ReadPng(Path.Combine(directory, "footer" + Suffix + ".png"));
        Assert.Equal((200, 100), (footer.Width, footer.Height));
    }

    [Fact]
    public async Task Refuses_fullPage_on_an_engine_that_captures_the_viewport_only_and_a_clip_on_a_locator_before_it_reads_the_screen_and_a_clip_outside_the_viewport_at_once()
    {
        var engine = new ScreenEngine();
        using var project = new ScreenProject(engine);
        var noFullPage = await project.RunAsync("refused", "no full page", screen =>
            Expect.That(screen).ToHaveScreenshotAsync("page", new ScreenScreenshotOptions { FullPage = true })
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", noFullPage?.Code);
        Assert.Equal("the fake engine captures the viewport only", noFullPage!.Message);

        // The Screen's own options carry the region; a locator's ScreenshotOptions have no place for one, so a locator's call reaches the same refusal through the screen options it converts to.
        var locatorClip = await project.RunAsync("refused", "locator clip", screen =>
            ScreenshotAssertion.ExpectScreenshotAsync(
                screen,
                screen.GetByRole("button"),
                negated: false,
                message: null,
                name: "button",
                options: new ScreenScreenshotOptions { Clip = new ScreenshotClip(0, 0, 10, 10) },
                callerFile: null,
                cancellationToken: default
            )
        );
        Assert.Equal("INVALID_ARGUMENT", locatorClip?.Code);
        Assert.Contains(
            "on a locator compares the match's box and takes no clip",
            locatorClip!.Message,
            StringComparison.Ordinal
        );

        // The viewport does not grow while the call waits, so a clip outside it fails at once, not at the timeout.
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var below = await project.RunAsync("refused", "clip below the viewport", screen =>
            Expect
                .That(screen)
                .ToHaveScreenshotAsync(
                    "below",
                    new ScreenScreenshotOptions
                    {
                        Clip = new ScreenshotClip(0, ScreenEngine.Height + 10, 10, 10),
                        Timeout = TimeSpan.FromSeconds(20),
                    }
                )
        );
        Assert.Equal("INVALID_ARGUMENT", below?.Code);
        Assert.Contains(
            $"is outside the {ScreenEngine.Width}x{ScreenEngine.Height} viewport",
            below!.Message,
            StringComparison.Ordinal
        );
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10));
        Assert.Single(engine.Asked);
    }

    [Fact]
    public async Task Fails_on_a_screen_of_another_size_on_a_not_that_still_matches_and_with_one_screenshot_before_the_timeout_honors_threshold()
    {
        var engine = new ScreenEngine();
        using var project = new ScreenProject(engine);
        var half = new ScreenshotOptions { Timeout = TimeSpan.FromMilliseconds(500) };
        Task Size(Screen screen) => Expect.That(screen).ToHaveScreenshotAsync("small", half);
        Task Negated(Screen screen) => Expect.That(screen).Not.ToHaveScreenshotAsync("home", half);
        async Task Threshold(Screen screen)
        {
            await Expect.That(screen).ToHaveScreenshotAsync("home", half);
            await Expect
                .That(screen)
                .ToHaveScreenshotAsync(
                    "home",
                    new ScreenshotOptions { Threshold = 0, Timeout = TimeSpan.FromMilliseconds(500) }
                );
        }

        // The first run writes every screenshot; the small one is then replaced by one of another size.
        await project.RunAsync("edges", "size", Size);
        await project.RunAsync("edges", "negated", Negated);
        await project.RunAsync("edges", "threshold", Threshold);
        var small = new RgbaImage(10, 10, Enumerable.Repeat((byte)255, 400).ToArray());
        File.WriteAllBytes(
            Path.Combine(project.Snapshots("edges"), "small" + Suffix + ".png"),
            ImageOps.EncodePng(small)
        );

        engine.Current = () => ScreenEngine.Shot(ScreenEngine.White, (0, 0, 250));
        var size = await project.RunAsync("edges", "size", Size);
        Assert.Contains(
            "a "
                + ScreenEngine.Width
                + "x"
                + ScreenEngine.Height
                + " screenshot where tests/edges.e2e.ts-snapshots/small"
                + Suffix
                + ".png is 10x10",
            size!.Message,
            StringComparison.Ordinal
        );
        var negated = await project.RunAsync("edges", "negated", Negated, newRun: false);
        Assert.Contains("the screen still matches", negated!.Message, StringComparison.Ordinal);
        // The default threshold lets the first call pass; the second, exact, finds every pixel of the button.
        var threshold = await project.RunAsync("edges", "threshold", Threshold, newRun: false);
        Assert.Contains(ButtonPixels + " pixels", threshold!.Message, StringComparison.Ordinal);

        // One capture outlasts the whole 1 s budget, on a clock the test moves so a loaded runner cannot shift it.
        var clock = new SteppingTime();
        engine.BeforeCapture = () => Task.Delay(TimeSpan.FromMilliseconds(1100), clock);
        using var late = new ScreenProject(engine);
        await using var open = await late.OpenScreenAsync("late", "home", clock);
        var matching = Home(open.Screen);
        await clock.RunAsync(matching.ContinueWith(_ => { }, TaskScheduler.Default));
        var timedOut = Assert.IsAssignableFrom<E2EException>(await Record.ExceptionAsync(() => matching));
        Assert.Contains("took 1 screenshot before the timeout", timedOut.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reports_the_mismatch_it_saw_when_the_deadline_cuts_off_a_later_capture_and_a_capture_that_hung_as_a_timeout()
    {
        var engine = new ScreenEngine();
        using var project = new ScreenProject(engine);
        await project.RunAsync("home", "home", Home);
        var captures = 0;
        var hangsAt = 3;
        engine.Current = () => ScreenEngine.Shot(ScreenEngine.White, ScreenEngine.Red);

        // The captures and the polls wait on a clock the test moves, as upstream's fake timers do: with real waits, a loaded runner
        // starts the capture that must be cut off by the deadline, or the one that must hang with budget left, at the wrong time.
        var clock = new SteppingTime();
        engine.BeforeCapture = async () =>
        {
            if (++captures != hangsAt)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(300), clock);
                return;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(1200), clock);
            throw new EngineException(EngineErrorCodes.OperationTimeout, "the screenshot outlived its budget");
        };

        async Task<E2EException?> RunHomeAsync()
        {
            await using var open = await project.OpenScreenAsync("home", "home", clock);
            var matching = Home(open.Screen);
            await clock.RunAsync(matching.ContinueWith(_ => { }, TaskScheduler.Default));
            return await Record.ExceptionAsync(() => matching) as E2EException;
        }

        var error = await RunHomeAsync();
        Assert.Equal("ASSERTION_FAILED", error?.Code);
        Assert.Contains(ButtonPixels + " pixels", error!.Message, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(project.ResultsOf("home"), "screenshots", "home-diff.png")));

        // The second capture starts with most of the budget left and never answers: that is a hang, not the deadline.
        captures = 0;
        hangsAt = 2;
        var hung = await RunHomeAsync();
        Assert.Equal("ACTION_FAILED", hung?.Code);
        Assert.Contains("timed out", hung!.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Partial_Passes_every_call_without_reading_the_screen_under_ignoreSnapshots_from_the_config_or_the_run_and_still_checks_its_arguments()
    {
        var engine = new ScreenEngine();
        using var project = new ScreenProject(engine);
        var steps = new List<E2E.Reports.ReportStep>();

        var ignored = await project.RunAsync(
            "home",
            "ignored",
            async screen =>
            {
                await Expect.That(screen).ToHaveScreenshotAsync("home.png");
                await Expect.That(screen.GetByRole("button")).Not.ToHaveScreenshotAsync("home.png");
            },
            ignore: true,
            steps: steps
        );
        Assert.Null(ignored);
        var shots = steps.Where(step => step.Api.EndsWith("toHaveScreenshot", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, shots.Count);
        Assert.Equal("screen vs home.png (ignored)", shots[0].Label);
        Assert.Contains("vs home.png (ignored)", shots[1].Label, StringComparison.Ordinal);
        Assert.All(shots, step => Assert.Equal(E2E.Reports.StepStatus.Passed, step.Status));

        var checkedCall = await project.RunAsync(
            "home",
            "still checked",
            screen =>
                Expect.That(screen).ToHaveScreenshotAsync("home.png", new ScreenshotOptions { MaxDiffPixels = -1 }),
            ignore: true
        );
        Assert.Equal("INVALID_ARGUMENT", checkedCall?.Code);
        Assert.Empty(engine.Asked);
        Assert.False(Directory.Exists(Path.Combine(project.Directory, "tests", "home.e2e.ts-snapshots")));

        var compared = await project.RunAsync("home", "ignored", Home);
        Assert.Contains("no stored screenshot", compared!.Message, StringComparison.Ordinal);
        var stored = project.Snapshots("home");
        var files = Directory.GetFiles(stored).Order().ToArray();
        var reads = engine.Asked.Count;
        var byFlag = await project.RunAsync("home", "ignored", Home, update: true, ignore: true);
        Assert.Null(byFlag);
        Assert.Equal(reads, engine.Asked.Count);
        Assert.Equal(files, Directory.GetFiles(stored).Order().ToArray());
    }

    [Fact]
    public async Task Passes_a_not_on_the_first_capture_that_differs()
    {
        var engine = new ScreenEngine();
        using var project = new ScreenProject(engine);
        await project.RunAsync("home", "home", Home);
        var captures = 0;
        engine.Current = () => ScreenEngine.Shot(ScreenEngine.White, ScreenEngine.Red);
        engine.BeforeCapture = () =>
        {
            captures++;
            return Task.CompletedTask;
        };
        await using var open = await project.OpenScreenAsync("home", "home", TimeProvider.System);
        await Expect.That(open.Screen).Not.ToHaveScreenshotAsync("home.png", Quick);
        Assert.Equal(1, captures);
    }

    [Fact]
    public async Task Passes_no_repeat_against_a_screenshot_another_worker_wrote_in_the_same_run_and_names_an_unnamed_one_after_a_long_title_within_a_file_names_bytes()
    {
        using var project = new ScreenProject(new ScreenEngine());
        var title = string.Concat(Enumerable.Repeat("スクリーンショット", 10));
        static Task Unnamed(Screen screen) => Expect.That(screen).ToHaveScreenshotAsync(Quick);
        var first = await project.RunAsync("repeat", title, Unnamed);
        var second = await project.RunAsync("repeat", title, Unnamed, newRun: false);
        Assert.NotNull(first);
        Assert.NotNull(second);
        var file = Path.GetFileName(Directory.GetFiles(project.Snapshots("repeat")).Single());
        Assert.Matches("^[スクリーンショット]+-[0-9a-f]{8}-1-fake-", file);
        Assert.True(System.Text.Encoding.UTF8.GetByteCount(file) <= 150);
    }

    [Fact]
    public Task Refuses_a_name_with_a_path_separator_before_it_reads_the_screen() =>
        RefusesBeforeItReadsTheScreen("../home", new ScreenshotOptions(), "name must be a file name");

    [Fact]
    public Task Refuses_a_threshold_above_1_before_it_reads_the_screen() =>
        RefusesBeforeItReadsTheScreen(
            "home",
            new ScreenshotOptions { Threshold = 2 },
            "threshold must be a number from 0 to 1"
        );

    [Fact]
    public Task Refuses_a_negative_timeout_before_it_reads_the_screen() =>
        RefusesBeforeItReadsTheScreen(
            "home",
            new ScreenshotOptions { Timeout = TimeSpan.FromMilliseconds(-1) },
            "timeout must be a finite number of milliseconds, 0 or more"
        );

    [Fact]
    public Task Refuses_a_mask_that_is_not_a_locator_before_it_reads_the_screen() =>
        RefusesBeforeItReadsTheScreen(
            "home",
            new ScreenshotOptions { Mask = [null!] },
            "mask must be an array of locators"
        );

    [Fact]
    public Task Refuses_a_mask_color_that_is_not_rrggbb_before_it_reads_the_screen() =>
        RefusesBeforeItReadsTheScreen(
            "home",
            new ScreenshotOptions { MaskColor = "red" },
            "maskColor must be a color written #rrggbb"
        );

    [Fact]
    public Task Refuses_a_mask_region_with_no_height_before_it_reads_the_screen() =>
        RefusesBeforeItReadsTheScreen(
            "home",
            new ScreenshotOptions { MaskRegions = [new ScreenshotClip(0, 0, 10, 0)] },
            "maskRegions[0] must be { x, y, width, height }"
        );

    [Fact]
    public Task Refuses_a_mask_region_with_a_coordinate_that_is_not_finite_before_it_reads_the_screen() =>
        RefusesBeforeItReadsTheScreen(
            "home",
            new ScreenshotOptions
            {
                MaskRegions =
                [
                    new ScreenshotClip(0, 0, 10, 10),
                    new ScreenshotClip(double.PositiveInfinity, 0, 10, 10),
                ],
            },
            "maskRegions[1] must be { x, y, width, height }"
        );

    [Fact]
    public Task Refuses_a_mask_region_that_is_a_hole_in_the_array_before_it_reads_the_screen() =>
        RefusesBeforeItReadsTheScreen(
            "home",
            new ScreenshotOptions { MaskRegions = [null!, new ScreenshotClip(0, 0, 10, 10)] },
            "maskRegions[0] must be { x, y, width, height }"
        );

    [Fact]
    public Task Refuses_maskRegions_that_are_an_empty_sparse_array_before_it_reads_the_screen() =>
        RefusesBeforeItReadsTheScreen(
            "home",
            new ScreenshotOptions { MaskRegions = new ScreenshotClip[1] },
            "maskRegions[0] must be { x, y, width, height }"
        );

    [Fact]
    public Task Refuses_a_name_too_long_for_a_file_name_before_it_reads_the_screen() =>
        RefusesBeforeItReadsTheScreen(
            string.Concat(Enumerable.Repeat("あ", 60)),
            new ScreenshotOptions(),
            "at most 150 bytes"
        );

    [Fact]
    public Task Refuses_an_empty_clip_before_it_reads_the_screen() =>
        RefusesBeforeItReadsTheScreen(
            "home",
            new ScreenScreenshotOptions { Clip = new ScreenshotClip(0, 0, 0, 10) },
            "clip must be { x, y, width, height }"
        );

    private static async Task RefusesBeforeItReadsTheScreen(
        string name,
        ScreenScreenshotOptions options,
        string message
    )
    {
        var engine = new ScreenEngine();
        using var project = new ScreenProject(engine);
        var error = await project.RunAsync("invalid", "invalid", screen =>
            Expect.That(screen).ToHaveScreenshotAsync(name, options)
        );
        Assert.Equal("INVALID_ARGUMENT", error?.Code);
        Assert.Contains(message, error!.Message, StringComparison.Ordinal);
        Assert.Equal(0, engine.Captures);
    }

    [Fact]
    public async Task Refuses_a_not_with_nothing_stored_to_differ_from()
    {
        using var project = new ScreenProject(new ScreenEngine());
        var error = await project.RunAsync("negated", "negated", screen =>
            Expect.That(screen).Not.ToHaveScreenshotAsync("home")
        );
        Assert.Equal("ASSERTION_FAILED", error?.Code);
        Assert.Contains("no stored screenshot", error!.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fails_a_locator_under_a_missing_frame_as_an_assertion_not_a_missing_locator()
    {
        var engine = new ScreenEngine
        {
            LocateError = () =>
                new EngineException(EngineErrorCodes.FrameNotFound, "no frame matches \"#late\"", retryable: true),
        };
        using var project = new ScreenProject(engine);
        var error = await project.RunAsync("framed", "framed", async screen =>
        {
            await Expect
                .That(screen.GetByRole("button"))
                .ToHaveScreenshotAsync("button", new ScreenshotOptions { Timeout = TimeSpan.FromMilliseconds(300) });
        });
        Assert.Equal("ASSERTION_FAILED", error?.Code);
        Assert.Contains("no node matches", error!.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Opens_a_locator_and_a_screen_screenshot_failure_with_the_callers_message_when_none_is_stored_in_CI_too_and_on_a_mismatch()
    {
        var engine = new ScreenEngine();
        using var project = new ScreenProject(engine);
        var cases = new (string Title, string Message, Func<Screen, Task> Run)[]
        {
            ("button", "the button kept its style", screen =>
                Expect
                    .That(screen.GetByRole("button"), "the button kept its style")
                    .ToHaveScreenshotAsync("button", Quick)
            ),
            ("page", "the page kept its look", screen =>
                Expect.That(screen, "the page kept its look").ToHaveScreenshotAsync("page", Quick)
            ),
        };

        foreach (var (title, message, run) in cases)
        {
            var inCi = await project.RunAsync("labelled", title, run, ci: true);
            Assert.StartsWith(message + ": expect", inCi!.Message, StringComparison.Ordinal);
            Assert.Contains(
                "toHaveScreenshot failed\nno stored screenshot at ",
                inCi.Message,
                StringComparison.Ordinal
            );
            Assert.Contains("CI writes none", inCi.Message, StringComparison.Ordinal);
        }

        foreach (var (title, message, run) in cases)
        {
            var written = await project.RunAsync("labelled", title, run);
            Assert.StartsWith(message + ": expect", written!.Message, StringComparison.Ordinal);
            Assert.Contains("no stored screenshot at ", written.Message, StringComparison.Ordinal);
        }

        engine.Current = () => ScreenEngine.Shot(ScreenEngine.White, ScreenEngine.Red);
        foreach (var (title, message, run) in cases)
        {
            var changed = await project.RunAsync("labelled", title, run);
            Assert.Equal("ASSERTION_FAILED", changed?.Code);
            Assert.StartsWith(message + ": expect", changed!.Message, StringComparison.Ordinal);
            Assert.Contains("toHaveScreenshot failed\n", changed.Message, StringComparison.Ordinal);
            Assert.Contains("pixels", changed.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Opens_a_negated_locator_and_screen_screenshot_failure_with_the_callers_message()
    {
        using var project = new ScreenProject(new ScreenEngine());
        var locator = await project.RunAsync("negated", "labelled", screen =>
            Expect.That(screen.GetByRole("button"), "the button restyled").Not.ToHaveScreenshotAsync("button")
        );
        Assert.Equal("ASSERTION_FAILED", locator?.Code);
        Assert.StartsWith("the button restyled: expect", locator!.Message, StringComparison.Ordinal);
        Assert.Contains("not.toHaveScreenshot failed\nno stored screenshot", locator.Message, StringComparison.Ordinal);

        var page = await project.RunAsync("negated", "labelled screen", screen =>
            Expect.That(screen, "the page changed").Not.ToHaveScreenshotAsync("page")
        );
        Assert.Equal("ASSERTION_FAILED", page?.Code);
        Assert.StartsWith("the page changed: expect", page!.Message, StringComparison.Ordinal);
        Assert.Contains("not.toHaveScreenshot failed\nno stored screenshot", page.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Partial: upstream also declares <c>mode A#</c> with <c>platforms: []</c>, and a test registered in memory has no platforms option.
    /// </summary>
    [Fact]
    public async Task Partial_gives_tests_whose_titles_differ_only_in_symbols_unnamed_screenshots_of_their_own_and_keeps_the_names_that_did_not_collide()
    {
        var engine = new ScreenEngine();
        using var project = new ScreenProject(engine);
        static async Task Screenshot(E2ESession session)
        {
            await session.Screen.NavigateAsync("/");
            await Expect
                .That(session.Screen)
                .ToHaveScreenshotAsync(new ScreenScreenshotOptions { Timeout = TimeSpan.FromSeconds(1) });
        }

        var checkout = string.Concat(Enumerable.Repeat("checkout ", 13));
        await Runner.RunAsync(
            new RunOptions
            {
                Cwd = project.Directory,
                RawConfig = """
                {
                  "cache": "off",
                  "targets": [
                    { "name": "fake", "app": { "url": "https://app.test" } },
                    { "name": "other", "app": { "url": "https://app.test" } }
                  ]
                }
                """,
                NoCache = true,
                Tests = new InMemoryTests(
                    "tests/symbols.e2e.ts",
                    [
                        .. new[] { "theme C", "theme C++", "theme D", checkout + "C++", checkout + "C#" }.Select(
                            title => new InMemoryTest(title, Screenshot)
                        ),
                        new InMemoryTest("C", Screenshot) { Scopes = [new InMemoryScope([], [], "theme")] },
                        new InMemoryTest("mode A", Screenshot) { Targets = ["fake"] },
                        new InMemoryTest("mode A+", Screenshot) { Targets = ["other"] },
                    ]
                ),
                DeclaredEngines = new Dictionary<string, Engine<object>>
                {
                    ["fake"] = engine.Engine,
                    ["other"] = engine.Engine,
                },
                Env = new Dictionary<string, string?> { ["CI"] = "" },
            }
        );

        var files = Directory.GetFiles(project.Snapshots("symbols")).Select(file => Path.GetFileName(file)).ToList();
        var cut = string.Concat(Enumerable.Repeat("checkout-", 11)) + "c";
        var platform = ScreenshotContext.OperatingSystemName();
        Assert.Equal(3, files.Count(file => Regex.IsMatch(file, $"^theme-c-[0-9a-f]{{8}}-1-fake-")));
        Assert.Contains($"theme-d-1{Suffix}.png", files);
        Assert.Contains($"{cut}-23f101c4-1{Suffix}.png", files);
        Assert.Contains($"{cut}-c92879d6-1{Suffix}.png", files);
        Assert.Contains($"mode-a-1{Suffix}.png", files);
        Assert.Contains($"mode-a-1-other-{platform}.png", files);
    }

    [Fact]
    public async Task Scales_fractional_maskRegions_to_device_pixels_with_scale_device_on_a_screen_a_clip_a_locator_and_a_full_page_and_covers_a_fractional_dom_mask_snapped_either_way_but_none_of_a_collapsed_one()
    {
        var engine = new ScreenEngine
        {
            DomClasses = true,
            ClockRect = new BoundingBox(161.25, 11.6, 101.6, 40.8),
            Current = () => ScreenEngine.Shot(ScreenEngine.White, ScreenEngine.Blue, 2),
        };
        using var project = new ScreenProject(engine);
        var paged = new ScreenEngine
        {
            FullPage = true,
            DomClasses = true,
            ClockRect = new BoundingBox(50.25, 120.5, 30, 0),
            Current = () => ScreenEngine.Page(ScreenEngine.Height * 3, 600, 2),
        };
        using var onPage = new ScreenProject(paged);
        static ScreenScreenshotOptions Options(ScreenshotScale scale, ScreenshotClip? clip = null) =>
            new()
            {
                Scale = scale,
                Clip = clip,
                MaskRegions = [new ScreenshotClip(120.5, 50.5, 10, 10.25)],
                MaskColor = "#00ff00",
            };

        Assert.Null(
            await project.RunAsync(
                "regions",
                "regions",
                async screen =>
                {
                    await Expect.That(screen).ToHaveScreenshotAsync("css", Options(ScreenshotScale.Css));
                    await Expect.That(screen).ToHaveScreenshotAsync("whole", Options(ScreenshotScale.Device));
                    await Expect
                        .That(screen)
                        .ToHaveScreenshotAsync(
                            "clipped",
                            Options(ScreenshotScale.Device, new ScreenshotClip(90.25, 10.25, 100, 100))
                        );
                    await Expect
                        .That(screen.GetByRole("button"))
                        .ToHaveScreenshotAsync(
                            "button",
                            new ScreenshotOptions
                            {
                                Scale = ScreenshotScale.Device,
                                MaskRegions = [new ScreenshotClip(120.5, 50.5, 10, 10.25)],
                                MaskColor = "#00ff00",
                            }
                        );
                    await Expect
                        .That(screen)
                        .ToHaveScreenshotAsync(
                            "masked",
                            new ScreenScreenshotOptions
                            {
                                Scale = ScreenshotScale.Device,
                                Mask = [screen.GetByTestId("clock")],
                                MaskColor = "#00ff00",
                            }
                        );
                },
                update: true
            )
        );
        Assert.Null(
            await onPage.RunAsync(
                "regions",
                "page",
                screen =>
                    Expect
                        .That(screen)
                        .ToHaveScreenshotAsync(
                            "page",
                            new ScreenScreenshotOptions
                            {
                                FullPage = true,
                                Scale = ScreenshotScale.Device,
                                Clip = new ScreenshotClip(0, 650, 200, 100),
                                MaskRegions = [new ScreenshotClip(10.5, 700.5, 10, 10)],
                                Mask = [screen.GetByTestId("clock")],
                                MaskColor = "#00ff00",
                            }
                        ),
                update: true
            )
        );

        var button = ScreenEngine.Button;
        (
            ScreenProject Project,
            string Name,
            (int, int) Size,
            (int X, int Y) First,
            (int X, int Y) Last,
            (byte, byte, byte) Around
        )[] cases =
        [
            (project, "css", (ScreenEngine.Width, ScreenEngine.Height), (121, 51), (130, 60), ScreenEngine.Blue),
            (
                project,
                "whole",
                (ScreenEngine.Width * 2, ScreenEngine.Height * 2),
                (241, 101),
                (260, 121),
                ScreenEngine.Blue
            ),
            (project, "clipped", (200, 200), (60, 80), (79, 100), ScreenEngine.Blue),
            (project, "button", ((int)button.Width * 2, (int)button.Height * 2), (41, 1), (60, 21), ScreenEngine.Blue),
            (onPage, "page", (400, 200), (21, 101), (40, 120), ScreenEngine.White),
            (
                project,
                "masked",
                (ScreenEngine.Width * 2, ScreenEngine.Height * 2),
                (322, 23),
                (525, 104),
                ScreenEngine.White
            ),
        ];
        foreach (var (owner, name, size, first, last, around) in cases)
        {
            var image = ReadPng(Path.Combine(owner.Snapshots("regions"), name + Suffix + ".png"));
            Assert.Equal(size, (image.Width, image.Height));
            Assert.Equal((0, 255, 0), PixelAt(image, first.X, first.Y));
            Assert.Equal((0, 255, 0), PixelAt(image, last.X, last.Y));
            Assert.Equal(around, PixelAt(image, first.X - 1, first.Y));
            Assert.Equal(around, PixelAt(image, first.X, first.Y - 1));
            Assert.Equal((last.X - first.X + 1) * (last.Y - first.Y + 1), CountColor(image, (0, 255, 0)));
        }
    }
}

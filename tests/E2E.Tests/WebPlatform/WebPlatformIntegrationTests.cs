// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Buffers.Binary;
using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Internal;
using E2E.Reports;

namespace E2E.Tests.WebPlatform;

[Collection(BrowserCollection.Name)]
public sealed class WebPlatformIntegrationTests
{
    // Partial: upstream "passes" also checks report.json. Not ported, the port has no such feature. The upstream tests that read the
    // harness's step records are ported below over the session's steps.
    [Theory]
    [InlineData("deterministic queries and reads")]
    [InlineData("a textarea value compares raw")]
    [InlineData("toHaveAttribute reads the value attribute of plain fields")]
    [InlineData("a viewport set before the first navigation holds through app.open")]
    [InlineData("reads wait for a node that arrives late")]
    [InlineData("class assertions report the observed class on failure")]
    [InlineData("class assertions poll for a node that arrives late")]
    [InlineData("an empty class attribute is an empty class list")]
    [InlineData("reads under an absent frame answer with no match")]
    [InlineData("a nested absent frame counts as zero matches at once")]
    [InlineData("absence matchers and waits under an absent frame pass at once")]
    [InlineData("a *css= capture is refused before the last selector part")]
    [InlineData("toHaveURL ignoreCase folds the comparison")]
    [InlineData("toHaveURL reads the URL without its text fragment directive, as in Playwright")]
    [InlineData("string and RegExp URL patterns match what they name")]
    [InlineData("waitForURL reads URL globs, and toHaveURL compares exactly, as in Playwright")]
    [InlineData("toHaveRole compares the role the tree reads")]
    [InlineData("toBeEmpty reads an input or textarea by value and anything else by text content")]
    [InlineData("toBeEditable reads readonly, aria-readonly, and the disabled state")]
    [InlineData(
        "routes are attempt-scoped: registered before the first page, kept across restart and clearing storage"
    )]
    [InlineData("clicks hold the modifiers they name")]
    [InlineData(
        "contenteditable hosts are textboxes: reached by label and by role (an explicit role only), filled, and read as a value"
    )]
    public async Task Ported_scenario_passes(string title)
    {
        Assert.Null(await RunAsync(Scenarios[title]));
    }

    [Fact]
    public async Task Masks_a_canvas_area_that_repaints_every_frame_with_maskRegions_at_CSS_and_device_scale()
    {
        using var site = await FixtureApp.StartAsync();
        var project = Path.Combine(Path.GetTempPath(), "e2e-regions-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(project);
        try
        {
            await using var session = await E2ESession.StartAsync(
                new E2ESessionOptions
                {
                    Definition = EngineDefinitions.Of(
                        WebEngine.Create(
                            new WebEngineOptions
                            {
                                Headless = true,
                                DeviceScaleFactor = 2,
                                Viewport = new WebViewport(640, 480),
                            }
                        )
                    ),
                    HookApp = HookApps.At(site.Url),
                    BaseUrl = site.Url,
                    TestTitle = "regions",
                    TargetName = "scaled",
                    ProjectRoot = project,
                    SnapshotTestFileOf = _ => "tests/regions.e2e.ts",
                    UpdateSnapshots = true,
                    AssertionTimeout = TimeSpan.FromSeconds(10),
                }
            );
            var screen = session.Screen;
            await screen.NavigateAsync("/about");
            await session
                .Web()
                .EvaluateAsync<object>(
                    """
                    () => {
                      document.documentElement.style.background = 'rgb(255, 255, 255)';
                      document.body.style.margin = '0';
                      document.body.innerHTML = '<canvas width="600" height="400" style="display: block; width: 300px; height: 200px"></canvas><div style="height: 1000px"></div><section data-testid="tall" style="width: 200px; height: 1500px; background: rgb(0, 0, 255)"></section>';
                      const canvas = document.querySelector('canvas').getContext('2d');
                      canvas.fillStyle = 'rgb(0, 0, 255)';
                      canvas.fillRect(0, 0, 600, 400);
                      let frame = 0;
                      const paint = () => {
                        frame += 1;
                        canvas.fillStyle = frame % 2 === 0 ? 'rgb(255, 0, 0)' : 'rgb(255, 255, 0)';
                        canvas.fillRect(44, 64, 90, 30);
                        requestAnimationFrame(paint);
                      };
                      paint();
                    }
                    """
                );

            static ScreenScreenshotOptions Options(
                ScreenshotScale? scale = null,
                ScreenshotClip? clip = null,
                bool? fullPage = null
            ) =>
                new()
                {
                    MaskRegions = [new ScreenshotClip(20.5, 30.5, 50, 20)],
                    MaskColor = "#00ff00",
                    Scale = scale,
                    Clip = clip,
                    FullPage = fullPage,
                };

            await Expect.That(screen).ToHaveScreenshotAsync("css", Options());
            await Expect.That(screen).ToHaveScreenshotAsync("device", Options(ScreenshotScale.Device));
            await Expect
                .That(screen)
                .ToHaveScreenshotAsync("clip", Options(ScreenshotScale.Device, new ScreenshotClip(10, 10, 100, 100)));
            await Expect.That(screen).ToHaveScreenshotAsync("page", Options(ScreenshotScale.Device, fullPage: true));
            await Expect
                .That(screen.GetByTestId("tall"))
                .ToHaveScreenshotAsync(
                    "tall",
                    new ScreenshotOptions
                    {
                        MaskRegions = [new ScreenshotClip(20.5, 30.5, 50, 20)],
                        MaskColor = "#00ff00",
                        Scale = ScreenshotScale.Device,
                    }
                );

            (int[] Size, int[] Corner, int Count) Painted(string name)
            {
                var file = Assert.Single(
                    Directory.GetFiles(Path.Combine(project, "tests", "regions.e2e.ts-snapshots"), name + "-*")
                );
                var image = ImageOps.DecodePng(File.ReadAllBytes(file));
                var at = new List<int>();
                for (var index = 0; index < image.Width * image.Height; index++)
                {
                    if (
                        image.Data[index * 4] == 0
                        && image.Data[(index * 4) + 1] == 255
                        && image.Data[(index * 4) + 2] == 0
                    )
                    {
                        at.Add(index);
                    }
                }

                Assert.NotEmpty(at);
                return ([image.Width, image.Height], [at[0] % image.Width, at[0] / image.Width], at.Count);
            }

            void Check(string name, int[] size, int[] corner, int count)
            {
                var painted = Painted(name);
                Assert.Equal(size, painted.Size);
                Assert.Equal(corner, painted.Corner);
                Assert.Equal(count, painted.Count);
            }

            Check("css", [640, 480], [21, 31], 50 * 20);
            Check("device", [1280, 960], [41, 61], 100 * 40);
            Check("clip", [200, 200], [21, 41], 100 * 40);
            Check("page", [1280, 5400], [41, 61], 100 * 40);
            var tall = Painted("tall");
            Assert.Equal([400, 3000], tall.Size);
            Assert.Equal(100 * 40, tall.Count);
        }
        finally
        {
            Directory.Delete(project, recursive: true);
        }
    }

    [Fact]
    public async Task Scrolls_a_locator_screenshot_into_view_again_once_later_content_pushes_it_out_of_the_viewport()
    {
        using var site = await FixtureApp.StartAsync();
        var project = Path.Combine(Path.GetTempPath(), "e2e-pushed-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(project);
        try
        {
            await using var session = await E2ESession.StartAsync(
                new E2ESessionOptions
                {
                    Definition = EngineDefinitions.Of(WebEngine.Create(new WebEngineOptions { Headless = true })),
                    HookApp = HookApps.At(site.Url),
                    BaseUrl = site.Url,
                    TestTitle = "pushed",
                    TargetName = "chromium",
                    ProjectRoot = project,
                    SnapshotTestFileOf = _ => "tests/pushed.e2e.ts",
                    UpdateSnapshots = true,
                    AssertionTimeout = TimeSpan.FromSeconds(4),
                }
            );
            await session.App.OpenAsync();
            await session
                .Web()
                .EvaluateAsync<object>(
                    """
                    () => {
                      document.documentElement.style.overflowAnchor = 'none';
                      document.body.innerHTML = '<div id="spacer" style="height: 2000px"></div><section data-testid="card" style="width: 200px; height: 100px; background: rgb(0, 0, 255)"></section>';
                      addEventListener('scroll', () => { document.getElementById('spacer').style.height = '4000px'; }, { once: true });
                    }
                    """
                );

            await Expect.That(session.Screen.GetByTestId("card")).ToHaveScreenshotAsync("card.png");

            var file = Assert.Single(
                Directory.GetFiles(Path.Combine(project, "tests", "pushed.e2e.ts-snapshots"), "card-*")
            );
            var bytes = await File.ReadAllBytesAsync(file);
            Assert.Equal(
                (200, 100),
                (
                    BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16)),
                    BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20))
                )
            );
        }
        finally
        {
            Directory.Delete(project, recursive: true);
        }
    }

    [Fact]
    public async Task Downloads_are_captured_as_artifacts()
    {
        Assert.Null(
            await RunAsync(async session =>
            {
                await session.Screen.NavigateAsync("/downloads");
                var download = await session
                    .Web()
                    .WaitForDownloadAsync(() => session.Web().Locator("a[download]").TapAsync());
                Assert.Equal("report.csv", download.SuggestedFilename);
                Assert.True(Path.IsPathRooted(download.Path));
                Assert.Equal("id,total\n1,42\n", await File.ReadAllTextAsync(download.Path));
            })
        );
    }

    [Fact]
    public async Task Fails_a_download_that_never_started_with_the_wait_and_the_trigger_time_not_a_bare_timeout()
    {
        var error = Assert.IsType<TestException>(
            await RunAsync(async session =>
            {
                await session.Screen.NavigateAsync("/downloads");
                await session.Web().WaitForDownloadAsync(() => Task.Delay(200), TimeSpan.FromMilliseconds(500));
            })
        );
        Assert.Equal("ACTION_FAILED", error.Code);
        var timing = Regex.Match(
            error.Message,
            @"^no download started within (\d+)ms; the trigger resolved after (\d+)ms$"
        );
        Assert.True(timing.Success, error.Message);

        // The operation reports its remaining budget after setup, capped by the requested 500ms.
        var waitMs = int.Parse(timing.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        Assert.InRange(waitMs, 1, 500);

        // The trigger sleeps 200ms; a timer can fire a millisecond or two early.
        Assert.True(
            int.Parse(timing.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture) >= 190,
            error.Message
        );
    }

    [Fact]
    public async Task Attributes_a_download_to_the_fixture_step_that_produced_it_not_the_nested_tap()
    {
        var results = Directory.CreateTempSubdirectory("e2e-download-report-").FullName;
        try
        {
            using var site = await FixtureApp.StartAsync();
            await using var session = await E2ESession.StartAsync(
                new E2ESessionOptions
                {
                    Definition = EngineDefinitions.Of(WebEngine.Create(new WebEngineOptions { Headless = true })),
                    HookApp = HookApps.At(site.Url),
                    Model = new ScriptedModel(_ => ModelResponses.Done("passed", "unused")),
                    BaseUrl = site.Url,
                    TestTitle = "downloads are captured as artifacts",
                    ProjectRoot = results,
                    ResultsDirectory = Path.Combine(results, "results"),
                    ActionTimeout = TimeSpan.FromSeconds(5),
                    TestTimeout = TimeSpan.FromSeconds(30),
                    CacheEnabled = false,
                    Trace = new ResolvedRecording(RecordingMode.RetainOnFailure, RecordingSource.Target),
                }
            );
            await session.Screen.NavigateAsync("/downloads");
            await session.Web().WaitForDownloadAsync(() => session.Web().Locator("a[download]").TapAsync());
            session.Complete();
            await session.DisposeAsync();

            var attempt = session.Report()!.Run.Results[0].Attempts[0];
            var wait = attempt.Steps.First(step => step.Api == "context.waitForDownload");
            Assert.Single(wait.Artifacts);
            Assert.Empty(attempt.Steps.First(step => step.Api == "locator.tap").Artifacts);
            var download = attempt.Artifacts.First(artifact => artifact.Kind == ArtifactKind.Download);
            Assert.Contains("downloads/", download.Path, StringComparison.Ordinal);

            // Bytes the app served, not rewritten by the runner: the record says so.
            Assert.Equal("text/csv", download.MediaType);
            Assert.Equal(ArtifactRedaction.Incomplete, download.Redaction);
        }
        finally
        {
            Directory.Delete(results, recursive: true);
        }
    }

    [Fact]
    public async Task Fails_a_read_of_a_node_that_never_arrives_with_LOCATOR_NOT_FOUND_once_the_action_timeout_has_run()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var error = Assert.IsType<TestException>(
            await RunAsync(async session =>
            {
                await session.Screen.NavigateAsync("/classes");
                await session.Screen.GetByText("Never card").TextContentAsync();
            })
        );
        Assert.Equal("LOCATOR_NOT_FOUND", error.Code);
        Assert.Contains("Never card", error.Message, StringComparison.Ordinal);
        Assert.True(watch.Elapsed >= TimeSpan.FromSeconds(5), "failed after " + watch.Elapsed);
    }

    [Fact]
    public async Task Decides_absence_under_an_absent_frame_without_waiting_out_the_deadline()
    {
        var (error, steps) = await RunWithStepsAsync(
            Scenarios["absence matchers and waits under an absent frame pass at once"]
        );
        Assert.Null(error);
        var decided = steps
            .Where(step => step.Api.StartsWith("expect.", StringComparison.Ordinal) || step.Api == "locator.waitFor")
            .ToList();
        Assert.Equal(5, decided.Count);
        foreach (var step in decided)
        {
            Assert.True(step.DurationMs < 3000, step.Api + " took " + step.DurationMs + "ms");
        }
    }

    [Fact]
    public async Task Fails_an_action_under_an_absent_frame_with_LOCATOR_NOT_FOUND_once_its_timeout_has_run()
    {
        var (error, steps) = await RunWithStepsAsync(async session =>
        {
            await session.Screen.NavigateAsync("/frame");
            await session
                .Web()
                .FrameLocator("#absent")
                .GetByRole("button")
                .TapAsync(new ActionOptions { Timeout = TimeSpan.FromMilliseconds(800) });
        });
        Assert.Equal("LOCATOR_NOT_FOUND", Assert.IsType<TestException>(error).Code);
        var tap = steps.First(step => step.Api == "locator.tap");
        Assert.Equal(StepStatus.Failed, tap.Status);
        Assert.True(tap.DurationMs >= 800, "the tap failed after " + tap.DurationMs + "ms");
    }

    [Fact]
    public async Task Keeps_a_class_assertion_polling_while_the_node_is_missing_and_passes_once_it_arrives()
    {
        var (error, steps) = await RunWithStepsAsync(Scenarios["class assertions poll for a node that arrives late"]);
        Assert.Null(error);
        Assert.True(steps.First(step => step.Api == "expect.toHaveClass").DurationMs > 500);
    }

    [Fact]
    public async Task Fails_a_class_assertion_on_an_ambiguous_locator_with_LOCATOR_AMBIGUOUS_before_the_deadline()
    {
        var (error, steps) = await RunWithStepsAsync(async session =>
        {
            await session.Screen.NavigateAsync("/classes");
            await Expect.That(session.Web().Locator(".dup")).ToHaveClassAsync("dup", TimeSpan.FromMilliseconds(1800));
        });
        Assert.Equal("LOCATOR_AMBIGUOUS", Assert.IsType<TestException>(error).Code);
        Assert.True(steps.First(step => step.Api == "expect.toHaveClass").DurationMs < 1800);
    }

    [Fact]
    public async Task Fails_a_class_assertion_on_a_node_that_never_arrives_as_ASSERTION_FAILED_observing_no_node()
    {
        var (error, steps) = await RunWithStepsAsync(async session =>
        {
            await session.Screen.NavigateAsync("/classes");
            await Expect
                .That(session.Web().Locator("#never-card"))
                .ToHaveClassAsync("card", TimeSpan.FromMilliseconds(300));
        });
        var failure = Assert.IsType<TestException>(error);
        Assert.Equal("ASSERTION_FAILED", failure.Code);
        Assert.Contains("observed: no node", failure.Message, StringComparison.Ordinal);
        Assert.True(steps.First(step => step.Api == "expect.toHaveClass").DurationMs < 3000);
    }

    [Fact]
    public async Task Matches_an_empty_class_string_against_no_class_attribute_only_when_one_is_present()
    {
        var error = await RunAsync(async session =>
        {
            await session.Screen.NavigateAsync("/classes");
            await Expect.That(session.Screen.GetByTestId("items")).ToHaveClassAsync("", TimeSpan.FromMilliseconds(300));
        });
        var missing = Assert.IsType<TestException>(error);
        Assert.Equal("ASSERTION_FAILED", missing.Code);
        Assert.Contains("observed: no class attribute", missing.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Records_the_viewport_only_when_the_resize_succeeds()
    {
        var (error, steps) = await RunWithStepsAsync(Scenarios["record the viewport after a successful resize"]);
        Assert.Null(error);
        Assert.Equal(
            [
                (StepStatus.Passed, null),
                (StepStatus.Passed, "640x480@1"),
                (StepStatus.Failed, null),
                (StepStatus.Failed, null),
            ],
            steps
                .Where(step => step.Api == "context.setViewport")
                .Select(step =>
                    (
                        step.Status,
                        step.Viewport is { } viewport ? $"{viewport.Width}x{viewport.Height}@{viewport.Scale}" : null
                    )
                )
                .ToArray()
        );
    }

    [Fact]
    public async Task Sets_a_viewport_before_the_first_navigation_without_opening_a_page()
    {
        var (error, steps) = await RunWithStepsAsync(
            Scenarios["a viewport set before the first navigation opens no page"]
        );
        Assert.Equal(
            [("context.setViewport", StepStatus.Passed), ("locator.tap", StepStatus.Failed)],
            steps.Select(step => (step.Api, step.Status)).ToArray()
        );
        Assert.Equal("APP_NOT_OPEN", Assert.IsType<TestException>(error).Code);
    }

    [Fact]
    public async Task Fails_toHaveValue_on_a_textarea_against_the_raw_value_and_prints_what_it_compared()
    {
        // The web engine reports the value raw, and the matcher neither collapses the newlines to match nor prints a string it never compared.
        var error = Assert.IsType<TestException>(
            await RunAsync(Scenarios["a textarea value is never normalized to match"])
        );
        Assert.Equal("ASSERTION_FAILED", error.Code);
        Assert.Contains("observed: value \"line1\\n\\nline2  \"", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Denies_toHaveAttribute_on_a_password_field_that_has_a_value_attribute_with_POLICY_DENIED_negated_too()
    {
        // The engine withholds a secure field's value attribute, so the matcher must not read the gap as absent and pass the negated form.
        foreach (
            var title in new[]
            {
                "toHaveAttribute never judges a secure field",
                "a negated toHaveAttribute never judges a secure field",
            }
        )
        {
            var error = Assert.IsType<TestException>(await RunAsync(Scenarios[title]));
            Assert.Equal("POLICY_DENIED", error.Code);
            Assert.Contains("reading values from a secure field is denied", error.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("marker-5e0c", error.ToString(), StringComparison.Ordinal);
        }

        var control = Assert.IsType<TestException>(
            await RunAsync(Scenarios["a negated toHaveAttribute fails on a plain field that holds the same marker"])
        );
        Assert.Equal("ASSERTION_FAILED", control.Code);
        Assert.Contains("observed: attribute \"value\" \"marker-5e0c\"", control.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fails_toHaveRole_on_a_switch_asked_for_a_checkbox_naming_both_roles()
    {
        var error = Assert.IsType<TestException>(await RunAsync(Scenarios["toHaveRole fails on another role"]));
        Assert.Equal("ASSERTION_FAILED", error.Code);
        Assert.Contains(
            "expected: role \"checkbox\"\nobserved: role \"switch\"",
            error.Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Fails_toHaveRole_on_a_password_field_and_keeps_its_value_out_of_the_result()
    {
        var error = Assert.IsType<TestException>(
            await RunAsync(Scenarios["toHaveRole fails on a secure field without its value"])
        );
        Assert.Equal("ASSERTION_FAILED", error.Code);
        Assert.Contains(
            "expected: role \"searchbox\"\nobserved: role \"textbox\"",
            error.Message,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain("marker-7c1f", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Denies_toBeEmpty_on_a_password_field_and_keeps_its_value_out_of_the_result()
    {
        var error = Assert.IsType<TestException>(await RunAsync(Scenarios["toBeEmpty is denied on a secure field"]));
        Assert.Equal("POLICY_DENIED", error.Code);
        Assert.DoesNotContain("marker-9d2a", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fails_toBeEditable_on_a_read_only_textarea_naming_why()
    {
        var error = Assert.IsType<TestException>(await RunAsync(Scenarios["toBeEditable fails on a read-only field"]));
        Assert.Equal("ASSERTION_FAILED", error.Code);
        Assert.Contains("expected: editable\nobserved: read-only", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fails_a_negated_toBeEditable_on_a_button_naming_its_role()
    {
        var error = Assert.IsType<TestException>(
            await RunAsync(Scenarios["toBeEditable fails on a button, negated too"])
        );
        Assert.Equal("ASSERTION_FAILED", error.Code);
        Assert.Contains(
            "expected: not editable\nobserved: role \"button\", no read-only state",
            error.Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Denies_secure_value_reads_with_POLICY_DENIED()
    {
        var error = Assert.IsType<TestException>(await RunAsync(Scenarios["secure fields refuse value reads"]));
        Assert.Equal("POLICY_DENIED", error.Code);
    }

    [Fact]
    public async Task Denies_toHaveValue_on_a_filled_password_field_with_POLICY_DENIED_never_judging_it_empty()
    {
        // The engine withholds a secure field's value, so the matcher must not read the gap as '' and pass a filled password field as cleared.
        var error = Assert.IsType<TestException>(await RunAsync(Scenarios["toHaveValue never judges a secure field"]));
        Assert.Equal("POLICY_DENIED", error.Code);
        Assert.Contains("reading values from a secure field is denied", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("marker-9b1f", error.ToString(), StringComparison.Ordinal);
        var control = Assert.IsType<TestException>(
            await RunAsync(Scenarios["toHaveValue reads a plain field that holds the same marker"])
        );
        Assert.Equal("ASSERTION_FAILED", control.Code);
        Assert.Contains("observed: value \"marker-9b1f\"", control.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fails_a_negated_toHaveURL_ignoreCase_on_a_case_folded_match()
    {
        var error = Assert.IsType<TestException>(
            await RunAsync(async session =>
            {
                await session.Screen.NavigateAsync("/classes");
                await Expect
                    .That(session.Screen)
                    .Not.ToHaveURLAsync("/CLASSES", ignoreCase: true, timeout: TimeSpan.FromMilliseconds(300));
            })
        );
        Assert.Equal("ASSERTION_FAILED", error.Code);
        Assert.Matches(
            "^expect\\.not\\.toHaveURL failed\nexpected: not URL http://127\\.0\\.0\\.1:\\d+/CLASSES \\(ignoring case\\)\nobserved: URL http://127\\.0\\.0\\.1:\\d+/classes$",
            error.Message
        );
    }

    [Fact]
    public async Task Prints_a_URL_glob_as_written_not_resolved_into_a_URL_nothing_matches()
    {
        var error = Assert.IsType<TestException>(
            await RunAsync(async session =>
            {
                await session.Screen.NavigateAsync("/classes");
                await session
                    .Screen.Members<WebScreenMembers>()
                    .WaitForURLAsync("**/checkout", TimeSpan.FromMilliseconds(300));
            })
        );
        Assert.Equal("ASSERTION_FAILED", error.Code);
        Assert.Matches(
            "^screen\\.waitForURL failed\nexpected: URL \\*\\*/checkout\nobserved: URL http://127\\.0\\.0\\.1:\\d+/classes$",
            error.Message
        );
    }

    [Fact]
    public async Task Prints_a_relative_toHaveURL_expectation_resolved_against_the_app_URL_like_the_observed_one()
    {
        var error = Assert.IsType<TestException>(
            await RunAsync(async session =>
            {
                await session.Screen.NavigateAsync("/classes");
                await Expect.That(session.Screen).ToHaveURLAsync("/about", timeout: TimeSpan.FromMilliseconds(300));
            })
        );
        Assert.Equal("ASSERTION_FAILED", error.Code);
        Assert.Matches(
            "^expect\\.toHaveURL failed\nexpected: URL http://127\\.0\\.0\\.1:\\d+/about\nobserved: URL http://127\\.0\\.0\\.1:\\d+/classes$",
            error.Message
        );
    }

    [Fact]
    public async Task Denies_navigation_to_a_forbidden_scheme()
    {
        var error = Assert.IsType<TestException>(await RunAsync(Scenarios["forbidden URL schemes are refused"]));
        Assert.Equal("POLICY_DENIED", error.Code);
    }

    // Partial: upstream also reads the report (phase 'body', attempt.cleanup 'complete', no run errors). The port's session fails with the
    // handler's error, and the session releases without throwing; the phase and the cleanup field are the runner's and are not asserted.
    // The handler's assertion throws ASSERTION_FAILED by hand: the port has no expect(value).toBe.
    [Theory]
    [InlineData("route", "a route handler assertion that no step follows")]
    [InlineData("dialog", "a dialog handler assertion that no step follows")]
    public async Task Partial_Fails_a_handler_assertion_at_the_attempt_end_when_no_step_follows_it(
        string kind,
        string title
    )
    {
        var error = Assert.IsType<TestException>(await RunAsync(Scenarios[title]));
        Assert.Equal("ASSERTION_FAILED", error.Code);
        Assert.Contains(
            "Expected: \"" + (kind == "route" ? "POST" : "Are you sure?") + "\"",
            error.Message,
            StringComparison.Ordinal
        );
    }

    // Partial: upstream also reads the report's attempt result. The port reads the steps the session recorded.
    [Fact]
    public async Task Partial_Waits_for_a_response_and_a_request_a_predicate_accepts_labeled_as_a_predicate()
    {
        var (error, steps) = await RunWithStepsAsync(async session =>
        {
            await session.App.OpenAsync();
            var browser = session.Web();
            var response = browser.WaitForResponseAsync(async candidate =>
                candidate.Url.EndsWith("/api/flags", StringComparison.Ordinal)
                && !(await candidate.JsonAsync<System.Text.Json.JsonElement>()).GetProperty("betaBoard").GetBoolean()
            );
            var request = browser.WaitForRequestAsync(candidate =>
                candidate.Url.EndsWith("/api/flags", StringComparison.Ordinal) && candidate.Method == "GET"
            );
            await browser.GotoAsync("/flags");
            var seen = await response;
            Assert.Equal(200, seen.Status);
            Assert.Equal((await request).Url, seen.Request.Url);
        });
        Assert.Null(error);
        Assert.Equal(
            [
                ("context.waitForResponse", "predicate", StepStatus.Passed),
                ("context.waitForRequest", "predicate", StepStatus.Passed),
            ],
            steps
                .Where(step => step.Api is "context.waitForResponse" or "context.waitForRequest")
                .Select(step => (step.Api, step.Label, step.Status))
        );
    }

    // Partial: upstream also reads the report's attempt error code, ERROR for a plain throw. The port's session fails with the exception
    // the predicate threw, and the failed step names the call.
    [Fact]
    public async Task Partial_A_predicate_that_throws_fails_with_its_own_error()
    {
        var (error, steps) = await RunWithStepsAsync(async session =>
        {
            await session.App.OpenAsync();
            var waiting = session
                .Web()
                .WaitForResponseAsync(
                    new Func<PageResponse, bool>(_ => throw new InvalidCastException("predicate bug"))
                );
            await session.Web().GotoAsync("/flags");
            await waiting;
        });
        Assert.IsType<InvalidCastException>(error);
        Assert.Contains("predicate bug", error.Message, StringComparison.Ordinal);
        Assert.Equal("context.waitForResponse", steps.First(step => step.Status == StepStatus.Failed).Api);
    }

    // The port has no value matcher (upstream's expect(value).toBe), so the predicate's assertion throws the ASSERTION_FAILED it would.
    [Fact]
    public async Task Partial_An_expect_in_a_predicate_fails_as_an_assertion()
    {
        var (error, steps) = await RunWithStepsAsync(async session =>
        {
            await session.App.OpenAsync();
            var waiting = session
                .Web()
                .WaitForRequestAsync(candidate =>
                {
                    ExpectToBe(candidate.Method, "POST");
                    return true;
                });
            await session.Web().GotoAsync("/flags");
            await waiting;
        });
        var failure = Assert.IsType<TestException>(error);
        Assert.Equal("ASSERTION_FAILED", failure.Code);
        Assert.Contains("POST", failure.Message, StringComparison.Ordinal);
        Assert.Equal("context.waitForRequest", steps.First(step => step.Status == StepStatus.Failed).Api);
    }

    [Fact]
    public async Task Denies_a_wrapped_or_non_http_s_scheme_on_app_open_and_browser_goto_before_it_loads()
    {
        // A local file the wrapped schemes would load. A navigation that went through would show its text.
        var directory = Directory.CreateTempSubdirectory("e2e-schemes");
        var markerPath = Path.Combine(directory.FullName, "marker.txt");
        await File.WriteAllTextAsync(markerPath, "marker-local-file\n");
        var marker = new Uri(markerPath).AbsoluteUri;

        foreach (
            var url in new[]
            {
                "view-source:" + marker,
                "VIEW-SOURCE:" + marker,
                "  view-source:" + marker,
                "blob:http://127.0.0.1/x",
                "about:srcdoc",
            }
        )
        {
            var error = Assert.IsType<TestException>(
                await RunAsync(async session =>
                {
                    await session.App.OpenAsync();
                    await session.Screen.NavigateAsync(url);
                    Assert.DoesNotContain(
                        "marker-local-file",
                        await session.Web().EvaluateAsync<string>("() => document.body?.innerText ?? ''")
                    );
                })
            );
            Assert.Equal("POLICY_DENIED", error.Code);
            Assert.Matches("^forbidden URL scheme: (view-source|blob|about):$", error.Message);
        }

        var navigated = Assert.IsType<TestException>(
            await RunAsync(async session =>
            {
                await session.App.OpenAsync();
                await session.Web().GotoAsync("view-source:" + marker);
                Assert.DoesNotContain(
                    "marker-local-file",
                    await session.Web().EvaluateAsync<string>("() => document.body?.innerText ?? ''")
                );
            })
        );
        Assert.Equal("POLICY_DENIED", navigated.Code);
        Assert.Equal("forbidden URL scheme: view-source:", navigated.Message);

        Assert.Null(
            await RunAsync(async session =>
            {
                await session.App.OpenAsync();
                await session.Screen.NavigateAsync("about:blank");
                await session.Web().GotoAsync("about:blank");
                Assert.Equal("about:blank", await session.Web().UrlAsync());
            })
        );

        var cookie = Assert.IsType<TestException>(
            await RunAsync(async session =>
            {
                await session.App.OpenAsync();
                await session
                    .Web()
                    .SetCookiesAsync([
                        new BrowserCookie
                        {
                            Name = "flavor",
                            Value = "oatmeal",
                            Url = "about:blank",
                        },
                    ]);
            })
        );
        Assert.Equal("POLICY_DENIED", cookie.Code);
        Assert.Equal("cookie URL must be http(s): about:blank", cookie.Message);
        directory.Delete(recursive: true);
    }

    // The upstream kitchen-sink tests these assertions read, by title.
    private static readonly Dictionary<string, Func<E2ESession, Task>> Scenarios = new()
    {
        ["reads wait for a node that arrives late"] = async session =>
        {
            await session.Screen.NavigateAsync("/classes");
            Assert.Equal("card late", await session.Web().Locator("#late-card").GetAttributeAsync("class"));
            Assert.Equal("Late card", await session.Screen.GetByText("Late card").TextContentAsync());
        },
        ["class assertions report the observed class on failure"] = async session =>
        {
            await session.App.OpenAsync();
            var failure = await Assert.ThrowsAsync<TestException>(() =>
                Expect
                    .That(session.Screen.Members<WebScreenMembers>().Locator("#class-card"))
                    .ToHaveClassAsync("card inactive", TimeSpan.FromMilliseconds(300))
            );
            Assert.Contains("class \"card active\"", failure.Message, StringComparison.Ordinal);
        },
        ["class assertions poll for a node that arrives late"] = async session =>
        {
            await session.Screen.NavigateAsync("/classes");
            await Expect
                .That(session.Screen.Members<WebScreenMembers>().Locator("#late-card"))
                .ToHaveClassAsync("card late", TimeSpan.FromMilliseconds(1800));
        },
        ["an empty class attribute is an empty class list"] = async session =>
        {
            await session.Screen.NavigateAsync("/classes");
            await Expect.That(session.Screen.Members<WebScreenMembers>().Locator("#blank-card")).ToHaveClassAsync("");
        },
        ["reads under an absent frame answer with no match"] = async session =>
        {
            await session.Screen.NavigateAsync("/frame");
            var absent = session.Web().FrameLocator("#absent").GetByRole("button");
            Assert.Equal(0, await absent.CountAsync());
            Assert.Empty(await absent.AllAsync());
            Assert.Empty(await absent.AllTextContentsAsync());
            Assert.False(await absent.IsVisibleAsync());
            Assert.True(await absent.IsHiddenAsync());
        },
        ["a nested absent frame counts as zero matches at once"] = async session =>
        {
            await session.Screen.NavigateAsync("/frame-nested");
            Assert.Equal(
                0,
                await session.Web().FrameLocator("#outer").FrameLocator("#absent").GetByRole("button").CountAsync()
            );
        },
        ["absence matchers and waits under an absent frame pass at once"] = async session =>
        {
            await session.Screen.NavigateAsync("/frame");
            var absent = session.Web().FrameLocator("#absent").GetByRole("button");
            var wait = TimeSpan.FromSeconds(3);
            await Expect.That(absent).ToBeAttachedAsync(attached: false, timeout: wait);
            await Expect.That(absent).ToBeVisibleAsync(visible: false, timeout: wait);
            await Expect.That(absent).ToBeHiddenAsync(timeout: wait);
            await absent.WaitForAsync(new LocatorWaitForOptions { State = WaitForState.Detached, Timeout = wait });
            await absent.WaitForAsync(new LocatorWaitForOptions { State = WaitForState.Hidden, Timeout = wait });
        },
        ["a *css= capture is refused before the last selector part"] = async session =>
        {
            await session.App.OpenAsync();
            await Expect
                .That(
                    ((WindowScreen)session.Screen)
                        .Members<WebScreenMembers>()
                        .Locator("css=ul[data-testid=\"items\"] >> *css=li")
                )
                .ToHaveCountAsync(3);
            var capture = "no error";
            try
            {
                await ((WindowScreen)session.Screen)
                    .Members<WebScreenMembers>()
                    .Locator("*css=ul[data-testid=\"items\"] >> li")
                    .CountAsync();
            }
            catch (Exception ex)
            {
                capture = ex.Message;
            }

            Assert.Contains(
                "a selector that captures with * (*css=article >> text=Hello) is not supported",
                capture,
                StringComparison.Ordinal
            );
        },
        ["clicks hold the modifiers they name"] = async session =>
        {
            await session.App.OpenAsync();
            await session
                .Web()
                .EvaluateAsync<object?>(
                    """
                    () => {
                        document.body.innerHTML = '<button>Pick</button><p role="status"></p>';
                        const button = document.querySelector('button');
                        const status = document.querySelector('p');
                        const held = (event) =>
                            [event.type, event.shiftKey && 'shift', event.altKey && 'alt', event.ctrlKey && 'ctrl', event.metaKey && 'meta']
                                .filter(Boolean)
                                .join(' ');
                        button.addEventListener('click', (event) => { status.textContent = held(event); });
                        button.addEventListener('dblclick', (event) => { status.textContent = held(event); });
                        button.addEventListener('contextmenu', (event) => { event.preventDefault(); status.textContent = held(event); });
                        return null;
                    }
                    """
                );
            var pick = session.Screen.GetByRole("button", "Pick");
            var status = session.Screen.GetByRole("status");
            await pick.ClickAsync(new ClickOptions { Modifiers = [KeyModifier.Shift] });
            await Expect.That(status).ToHaveTextAsync("click shift");
            await pick.DoubleTapAsync(new ClickOptions { Modifiers = [KeyModifier.Alt] });
            await Expect.That(status).ToHaveTextAsync("dblclick alt");
            await pick.SecondaryTapAsync(new ClickOptions { Modifiers = [KeyModifier.Shift, KeyModifier.Control] });
            await Expect.That(status).ToHaveTextAsync("contextmenu shift ctrl");
            await pick.TapAsync();
            await Expect.That(status).ToHaveTextAsync("click");
        },
        ["waitForURL reads URL globs, and toHaveURL compares exactly, as in Playwright"] = async session =>
        {
            var screen = session.Screen.Members<WebScreenMembers>();
            await session.Screen.NavigateAsync("/classes?tab=a");
            await screen.WaitForURLAsync("**/classes?tab=a");
            await screen.WaitForURLAsync("/class*?tab=*");
            await screen.WaitForURLAsync("**/{about,classes}?tab=a");
            // toHaveURL reads `*` and `{` as themselves, so a URL with braces in its query compares exactly.
            await Expect
                .That(session.Screen)
                .Not.ToHaveURLAsync("**/classes?tab=a", timeout: TimeSpan.FromMilliseconds(300));
            // The port's navigate serializes with System.Uri, which encodes the braces; upstream's WHATWG navigation keeps them. Set the URL
            // from the page so toHaveURL compares braces as upstream does.
            await session
                .Screen.Members<WebScreenMembers>()
                .EvaluateAsync<object>("() => { globalThis.location.href = '/classes?filter={\"a\":1}'; }");
            await Expect.That(session.Screen).ToHaveURLAsync("/classes?filter={\"a\":1}");
        },
        ["toHaveURL ignoreCase folds the comparison"] = async session =>
        {
            await session.Screen.NavigateAsync("/classes");
            await Expect.That(session.Screen).ToHaveURLAsync("/CLASSES", ignoreCase: true);
            await Expect.That(session.Screen).ToHaveURLAsync(new Regex("CLASSES$"), ignoreCase: true);
            await Expect.That(session.Screen).Not.ToHaveURLAsync("/CLASSES", timeout: TimeSpan.FromMilliseconds(300));
        },
        ["toHaveURL reads the URL without its text fragment directive, as in Playwright"] = async session =>
        {
            await session.Screen.NavigateAsync("/classes#cards:~:text=card");
            await Expect.That(session.Screen).ToHaveURLAsync("/classes#cards");
            await session.Screen.NavigateAsync("/classes?tab=a#:~:text=card");
            await Expect.That(session.Screen).ToHaveURLAsync("/classes?tab=a");
        },
        ["string and RegExp URL patterns match what they name"] = async session =>
        {
            var browser = session.Web();
            var screen = session.Screen.Members<WebScreenMembers>();
            var flags = session.Screen.GetByRole("status", "Flags");
            var short200 = TimeSpan.FromMilliseconds(200);
            await session.Screen.NavigateAsync("/about");
            await Expect.That(session.Screen).ToHaveURLAsync("/about");
            await Expect.That(session.Screen).ToHaveURLAsync(new Regex("/about$"));
            await Expect.That(session.Screen).Not.ToHaveURLAsync("/other", timeout: short200);
            await Expect.That(session.Screen).Not.ToHaveURLAsync(new Regex("/other$"), timeout: short200);
            await screen.WaitForURLAsync(new Regex("/about$"));
            await browser.RouteAsync(new Regex("/other$"), route => route.AbortAsync());
            await browser.RouteAsync(new Regex("/api/flags$"), route =>
                route.FulfillAsync(
                    new RouteFulfillResponse { Json = new Dictionary<string, bool> { ["betaBoard"] = true } }
                )
            );
            var waiting = browser.WaitForResponseAsync(new Regex("/api/flags$"));
            await browser.GotoAsync("/flags");
            var response = await waiting;
            Assert.Matches("/api/flags$", response.Url);
            Assert.Equal(
                new Dictionary<string, bool> { ["betaBoard"] = true },
                await response.JsonAsync<Dictionary<string, bool>>()
            );
            await Expect.That(flags).ToHaveTextAsync("beta on");
            await browser.UnrouteAsync(new Regex("/api/flags$"));
            var real = browser.WaitForResponseAsync("**/api/flags");
            await screen.ReloadAsync();
            Assert.Equal(
                new Dictionary<string, bool> { ["betaBoard"] = false },
                await (await real).JsonAsync<Dictionary<string, bool>>()
            );
            await Expect.That(flags).ToHaveTextAsync("beta off");
        },
        ["routes are attempt-scoped: registered before the first page, kept across restart and clearing storage"] =
            async session =>
            {
                var flags = session.Screen.GetByRole("status", "Flags");
                await session
                    .Web()
                    .RouteAsync("**/api/flags", route =>
                        route.FulfillAsync(
                            new RouteFulfillResponse { Json = new Dictionary<string, bool> { ["betaBoard"] = true } }
                        )
                    );
                await session.Screen.NavigateAsync("/flags");
                await Expect.That(flags).ToHaveTextAsync("beta on");
                await session.App.RestartAsync();
                await session.Web().GotoAsync("/flags");
                await Expect.That(flags).ToHaveTextAsync("beta on");
                await session.Context.Storage.ClearAsync();
                await session.App.OpenAsync();
                await session.Web().GotoAsync("/flags");
                await Expect.That(flags).ToHaveTextAsync("beta on");
            },
        ["deterministic queries and reads"] = async session =>
        {
            var screen = session.Screen;
            await session.App.OpenAsync();

            await Expect.That(screen.GetByRole("heading", "Home")).ToBeVisibleAsync();
            await Expect.That(screen.GetByLabel("Email")).ToBeVisibleAsync();
            await Expect.That(screen.GetByPlaceholder("you@example.test")).ToBeVisibleAsync();
            await Expect.That(screen.GetByText("Item Alpha")).ToBeVisibleAsync();
            await Expect.That(screen.GetByDisplayValue("hello-value")).ToBeVisibleAsync();
            await Expect.That(screen.GetByTestId("items")).ToBeVisibleAsync();

            await Expect.That(screen.GetByTestId("item")).ToHaveCountAsync(3);
            await Expect.That(screen.GetByTestId("item").Filter("Beta")).ToHaveCountAsync(1);

            Assert.Equal(3, await screen.GetByTestId("item").CountAsync());

            var texts = new List<string>();
            foreach (var item in await screen.GetByTestId("item").AllAsync())
            {
                texts.Add(await item.TextContentAsync() ?? string.Empty);
            }

            Assert.Equal(["Item Alpha", "Item Beta", "Item Gamma"], texts);
            Assert.Equal(texts, await screen.GetByTestId("item").AllTextContentsAsync());
            Assert.Empty(await screen.GetByTestId("missing").AllAsync());
            await Expect
                .That(screen.GetByTestId("item"))
                .ToHaveTextAsync(["Item Alpha", new Regex("Beta"), "Item Gamma"]);
            await Expect.That(screen.GetByTestId("item")).ToContainTextAsync(["Alpha", "Beta", "Gamma"]);
            await Expect.That(screen.GetByTestId("item")).ToContainTextAsync(["Alpha", "Gamma"]);
            await Expect
                .That(screen.GetByTestId("item"))
                .Not.ToContainTextAsync(["Gamma", "Alpha"], timeout: TimeSpan.FromMilliseconds(200));
            await Expect
                .That(screen.GetByTestId("item"))
                .Not.ToHaveTextAsync(["Item Alpha", "Item Beta"], timeout: TimeSpan.FromMilliseconds(200));

            Assert.Null(await screen.GetByTestId("items").GetAttributeAsync("class"));
            Assert.Equal("card active", await session.Web().Locator("#class-card").GetAttributeAsync("class"));
            Assert.Equal(string.Empty, await screen.GetByLabel("Readonly").GetAttributeAsync("readonly"));
            Assert.Equal("/fixture.png", await session.Web().Locator("#fixture-image").GetAttributeAsync("src"));
            Assert.Equal("own", await session.Web().Locator("#class-card").GetAttributeAsync("constructor"));
            Assert.Null(await screen.GetByTestId("items").GetAttributeAsync("constructor"));
            Assert.Null(await screen.GetByTestId("items").GetAttributeAsync("toString"));
            Assert.Null(await screen.GetByTestId("items").GetAttributeAsync("__proto__"));
        },
        [
            "contenteditable hosts are textboxes: reached by label and by role (an explicit role only), filled, and read as a value"
        ] = async session =>
        {
            await session.Screen.NavigateAsync("/editor");
            var notes = session.Screen.GetByLabel("Notes");
            await Expect.That(notes).ToBeVisibleAsync();
            await notes.FillAsync("Hello");
            await Expect.That(notes).ToHaveValueAsync("Hello");
            Assert.Equal("Hello", await notes.InputValueAsync());
            await Expect.That(session.Screen.GetByTestId("notes")).ToHaveValueAsync("Hello");
            // getByRole runs Playwright's role selector, which knows a textbox only by an explicit role, so it finds no bare host
            // (the agent's tree lists it as a textbox, which a query by label or test id reaches), as upstream's.
            await Expect.That(session.Screen.GetByRole("textbox", "Notes")).ToHaveCountAsync(0);
            await Expect.That(session.Screen.GetByRole("textbox", "Message")).ToHaveCountAsync(1);
            await session.Screen.GetByRole("textbox", "Message").FillAsync("Hi");
            await Expect.That(session.Screen.GetByLabel("Message")).ToHaveValueAsync("Hi");
        },
        ["a textarea value compares raw"] = async session =>
        {
            await session.App.OpenAsync();
            await Expect.That(session.Screen.GetByLabel("Notes")).ToHaveValueAsync("line1\n\nline2  ");
            await Expect.That(session.Screen.GetByLabel("Notes")).ToHaveValueAsync(new Regex("^line1\n\nline2 {2}$"));
            await Expect
                .That(session.Screen.GetByLabel("Notes"))
                .Not.ToHaveValueAsync("line1 line2", TimeSpan.FromMilliseconds(200));
        },
        ["a textarea value is never normalized to match"] = async session =>
        {
            await session.App.OpenAsync();
            await Expect
                .That(session.Screen.GetByLabel("Notes"))
                .ToHaveValueAsync("line1 line2", TimeSpan.FromMilliseconds(500));
        },
        ["toHaveAttribute reads the value attribute of plain fields"] = async session =>
        {
            await session.Screen.NavigateAsync("/value-attributes");
            await Expect.That(session.Screen.GetByLabel("Plain")).ToHaveAttributeAsync("value", "marker-5e0c");
            await Expect
                .That(session.Screen.GetByLabel("Blank"))
                .Not.ToHaveAttributeAsync("value", TimeSpan.FromMilliseconds(200));
        },
        ["toHaveAttribute never judges a secure field"] = async session =>
        {
            await session.Screen.NavigateAsync("/value-attributes");
            await Expect.That(session.Screen.GetByLabel("Secret")).ToHaveAttributeAsync("value");
        },
        ["a negated toHaveAttribute never judges a secure field"] = async session =>
        {
            await session.Screen.NavigateAsync("/value-attributes");
            await Expect.That(session.Screen.GetByLabel("Secret")).Not.ToHaveAttributeAsync("value");
        },
        ["a negated toHaveAttribute fails on a plain field that holds the same marker"] = async session =>
        {
            await session.Screen.NavigateAsync("/value-attributes");
            await Expect
                .That(session.Screen.GetByLabel("Plain"))
                .Not.ToHaveAttributeAsync("value", TimeSpan.FromMilliseconds(500));
        },
        ["toHaveRole compares the role the tree reads"] = async session =>
        {
            await session.Screen.NavigateAsync("/role-matcher");
            var screen = session.Screen;
            var soon = TimeSpan.FromMilliseconds(200);
            await Expect.That(screen.GetByLabel("Name")).ToHaveRoleAsync("textbox");
            await Expect.That(screen.GetByLabel("Secret")).ToHaveRoleAsync("textbox");
            await Expect.That(screen.GetByTestId("logo")).ToHaveRoleAsync("img");
            await Expect.That(screen.GetByTestId("logo")).ToHaveRoleAsync("image");
            await Expect.That(screen.GetByTestId("title")).ToHaveRoleAsync("heading");
            await Expect.That(screen.GetByText("Wi-Fi")).ToHaveRoleAsync("switch");
            await Expect.That(screen.GetByText("Wi-Fi")).Not.ToHaveRoleAsync("checkbox", soon);
            await Expect.That(screen.GetByTestId("plain")).Not.ToHaveRoleAsync("button", soon);
            // An editing host reads as a textbox in the tree, though getByRole finds it by its tag's role.
            await Expect.That(screen.GetByRole("heading", "Untitled")).ToHaveRoleAsync("textbox");
        },
        ["toHaveRole fails on another role"] = async session =>
        {
            await session.Screen.NavigateAsync("/role-matcher");
            await Expect
                .That(session.Screen.GetByText("Wi-Fi"))
                .ToHaveRoleAsync("checkbox", TimeSpan.FromMilliseconds(500));
        },
        ["toHaveRole fails on a secure field without its value"] = async session =>
        {
            await session.Screen.NavigateAsync("/role-matcher");
            await Expect
                .That(session.Screen.GetByLabel("Secret"))
                .ToHaveRoleAsync("searchbox", TimeSpan.FromMilliseconds(300));
        },
        ["toBeEmpty reads an input or textarea by value and anything else by text content"] = async session =>
        {
            await session.Screen.NavigateAsync("/empty-matcher");
            var screen = session.Screen;
            await Expect.That(screen.GetByTestId("blank-input")).ToBeEmptyAsync();
            await Expect.That(screen.GetByTestId("blank-textarea")).ToBeEmptyAsync();
            await Expect.That(screen.GetByTestId("blank-div")).ToBeEmptyAsync();
            await Expect.That(screen.GetByTestId("blank-editor")).ToBeEmptyAsync();
            foreach (
                var testId in new[]
                {
                    "filled-input",
                    "space-input",
                    "adopted-input",
                    "text",
                    "hidden-text",
                    "combobox",
                    "listbox",
                    "textbox",
                    "aria-textbox",
                    "select",
                    "submit",
                    "checkbox",
                }
            )
            {
                await Expect.That(screen.GetByTestId(testId), testId).Not.ToBeEmptyAsync();
            }

            await screen.GetByTestId("blank-input").FillAsync("typed");
            await Expect.That(screen.GetByTestId("blank-input")).Not.ToBeEmptyAsync();
        },
        ["toBeEmpty is denied on a secure field"] = async session =>
        {
            await session.Screen.NavigateAsync("/empty-matcher");
            await Expect.That(session.Screen.GetByLabel("Secret")).Not.ToBeEmptyAsync();
        },
        ["toBeEditable reads readonly, aria-readonly, and the disabled state"] = async session =>
        {
            await session.Screen.NavigateAsync("/editable-matcher");
            var screen = session.Screen;
            await Expect.That(screen.GetByLabel("Name")).ToBeEditableAsync();
            await Expect.That(screen.GetByLabel("Size")).ToBeEditableAsync();
            // A native select reads readonly and ignores aria-readonly.
            await Expect.That(screen.GetByLabel("Size locked")).Not.ToBeEditableAsync();
            await Expect.That(screen.GetByLabel("Size aria")).ToBeEditableAsync();
            await Expect.That(screen.GetByTestId("editor")).ToBeEditableAsync();
            await Expect.That(screen.GetByLabel("Notes")).Not.ToBeEditableAsync();
            await Expect.That(screen.GetByLabel("Total")).ToBeEditableAsync(editable: false);
            // A fieldset disables the control inside it, though the control has no attribute.
            await Expect.That(screen.GetByLabel("Locked")).Not.ToBeEditableAsync();
            await Expect.That(screen.GetByLabel("Secret")).Not.ToBeEditableAsync();
            // Playwright parity: a native tag ignores aria-readonly, an ARIA role ignores
            // readonly and folds case, an element inside an editing host is editable.
            await Expect.That(screen.GetByLabel("Aria on input")).ToBeEditableAsync();
            await Expect.That(screen.GetByLabel("Upper case")).Not.ToBeEditableAsync();
            await Expect.That(screen.GetByTestId("editor-line")).ToBeEditableAsync();
            await Expect.That(screen.GetByLabel("Pick")).Not.ToBeEditableAsync();
            await Expect.That(screen.GetByLabel("Attribute on div")).ToBeEditableAsync();
            // An editing host with an aria-readonly role reads that attribute first.
            await Expect.That(screen.GetByLabel("Locked editor")).Not.ToBeEditableAsync();
            // An editing host with no ARIA role ignores aria-readonly; a grid cell reads it.
            await Expect.That(screen.GetByTestId("plain-host")).ToBeEditableAsync();
            await Expect.That(screen.GetByTestId("grid-cell")).Not.ToBeEditableAsync();
        },
        ["toBeEditable fails on a read-only field"] = async session =>
        {
            await session.Screen.NavigateAsync("/editable-matcher");
            await Expect
                .That(session.Screen.GetByLabel("Notes"))
                .ToBeEditableAsync(timeout: TimeSpan.FromMilliseconds(500));
        },
        ["toBeEditable fails on a button, negated too"] = async session =>
        {
            await session.Screen.NavigateAsync("/editable-matcher");
            await Expect
                .That(session.Screen.GetByRole("button", "Save"))
                .Not.ToBeEditableAsync(timeout: TimeSpan.FromMilliseconds(300));
        },
        ["secure fields refuse value reads"] = async session =>
        {
            await session.App.OpenAsync();
            await session.Screen.GetByLabel("Password").FillAsync("hunter2");
            await session.Screen.GetByLabel("Password").InputValueAsync();
        },
        ["toHaveValue never judges a secure field"] = async session =>
        {
            await session.App.OpenAsync();
            await session.Screen.GetByLabel("Password").FillAsync("marker-9b1f");
            await Expect.That(session.Screen.GetByLabel("Password")).ToHaveValueAsync(string.Empty);
        },
        ["toHaveValue reads a plain field that holds the same marker"] = async session =>
        {
            await session.App.OpenAsync();
            await session.Screen.GetByLabel("Email").FillAsync("marker-9b1f");
            await Expect
                .That(session.Screen.GetByLabel("Email"))
                .ToHaveValueAsync(string.Empty, TimeSpan.FromMilliseconds(500));
        },
        ["a viewport set before the first navigation holds through app.open"] = async session =>
        {
            await session.Web().SetViewportAsync(390, 600);
            await session.App.OpenAsync();
            Assert.Equal(390, await session.Web().EvaluateAsync<int>("() => window.innerWidth"));
            await session.App.RestartAsync();
            Assert.Equal(390, await session.Web().EvaluateAsync<int>("() => window.innerWidth"));
            await session.Context.Storage.ClearAsync();
            await session.App.OpenAsync();
            await session.App.OpenAsync();
            Assert.Equal(390, await session.Web().EvaluateAsync<int>("() => window.innerWidth"));
        },
        ["record the viewport after a successful resize"] = async session =>
        {
            await session.Web().SetViewportAsync(0, 480);
            await session.Web().SetViewportAsync(640, 480);
            var refused = await Assert.ThrowsAsync<TestException>(() => session.Web().SetViewportAsync(-1, 480));
            Assert.Equal("INVALID_ARGUMENT", refused.Code);
            await session.App.OpenAsync();
            var rejected = await Assert.ThrowsAnyAsync<Exception>(() => session.Web().SetViewportAsync(20000000, 480));
            Assert.Contains("setDeviceMetricsOverride", rejected.Message, StringComparison.Ordinal);
            Assert.Equal(640, await session.Web().EvaluateAsync<int>("() => window.innerWidth"));
            await session.App.RestartAsync();
            Assert.Equal(640, await session.Web().EvaluateAsync<int>("() => window.innerWidth"));
        },
        ["a viewport set before the first navigation opens no page"] = async session =>
        {
            await session.Web().SetViewportAsync(390, 600);
            await session
                .Screen.GetByTestId("items")
                .TapAsync(new ActionOptions { Timeout = TimeSpan.FromMilliseconds(200) });
        },
        ["forbidden URL schemes are refused"] = async session =>
        {
            await session.App.OpenAsync();
            await session.Screen.NavigateAsync("javascript:alert(1)");
        },
        ["a route handler assertion that no step follows"] = async session =>
        {
            await session
                .Web()
                .RouteAsync("**/api/flags.js", async route =>
                {
                    await route.FulfillAsync(new RouteFulfillResponse { Body = "", ContentType = "text/javascript" });
                    ExpectToBe(route.Request.Method, "POST");
                });
            await session.Screen.NavigateAsync("/script-flags");
        },
        ["a dialog handler assertion that no step follows"] = async session =>
        {
            await session.Screen.NavigateAsync("/dialog");
            await session
                .Web()
                .OnDialogAsync(async dialog =>
                {
                    await dialog.AcceptAsync();
                    ExpectToBe(dialog.Message, "Are you sure?");
                });
            await session.Screen.GetByRole("button", "Ask").TapAsync();
        },
    };

    // The port has no value matcher (upstream's expect(value).toBe), so a handler's assertion throws the ASSERTION_FAILED it would.
    private static void ExpectToBe(string actual, string expected)
    {
        if (!string.Equals(actual, expected, StringComparison.Ordinal))
        {
            throw new TestException(
                "ASSERTION_FAILED",
                $"expect(received).toBe(expected)\nExpected: \"{expected}\"\nReceived: \"{actual}\""
            );
        }
    }

    // Runs one upstream test body in its own session and returns what failed it, as the upstream run's result does.
    private static async Task<Exception?> RunAsync(Func<E2ESession, Task> body) =>
        (await RunWithStepsAsync(body)).Error;

    // RunAsync, with the steps the attempt recorded, as the upstream run's result keeps them.
    private static async Task<(Exception? Error, IReadOnlyList<StepRecord> Steps)> RunWithStepsAsync(
        Func<E2ESession, Task> body
    )
    {
        using var site = await FixtureApp.StartAsync();
        await using var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                Definition = EngineDefinitions.Of(WebEngine.Create(new WebEngineOptions { Headless = true })),
                HookApp = HookApps.At(site.Url),
                Model = new ScriptedModel(_ => ModelResponses.Done("passed", "unused")),
                BaseUrl = site.Url,
                TestTitle = "web platform",
                ActionTimeout = TimeSpan.FromSeconds(5),
                AssertionTimeout = TimeSpan.FromSeconds(4),
                TestTimeout = TimeSpan.FromSeconds(30),
            }
        );
        Exception? error = null;
        try
        {
            await body(session);
        }
        catch (Exception ex)
        {
            error = ex;
        }

        // The attempt end: a handler that failed with no step after it fails the attempt, as the runner's settleAttempt does.
        try
        {
            await session.SettleAttemptAsync();
        }
        catch (Exception ex)
        {
            error ??= ex;
        }

        session.Complete(error);
        return (error, session.StepRecords.ToList());
    }
}

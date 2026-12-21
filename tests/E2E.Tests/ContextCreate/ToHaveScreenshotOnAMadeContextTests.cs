// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Tests.ScreenPinning;

namespace E2E.Tests.ContextCreate;

/// <summary>Upstream: packages/e2e/tests/integration/context-create.test.ts, describe('toHaveScreenshot on a made context').</summary>
public sealed class ToHaveScreenshotOnAMadeContextTests
{
    /// <summary>Where the run keeps the screenshots: beside this test file, as the matcher keeps them beside the file a call was made from.</summary>
    private static string Snapshots([System.Runtime.CompilerServices.CallerFilePath] string file = "") =>
        file + "-snapshots";

    [Fact]
    public async Task Keeps_its_screenshots_beside_the_test_file_the_unnamed_ones_under_the_contexts_name()
    {
        var engine = new FakeScreensEngine(new FakeEngineBehavior { Navigation = true, Pixels = true });
        var project = RunProject.CreateProject();
        var snapshots = Snapshots();
        // Written beside the test file, so a run starts from none and leaves none.
        if (Directory.Exists(snapshots))
        {
            Directory.Delete(snapshots, recursive: true);
        }

        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = [new InMemoryTest("Both users see the counter", async session =>
                        {
                            var context = session.Context.Context!;
                            var reviewer = await context.CreateAsync(new ContextOptions { Name = "Reviewer" });
                            await session.Screen.NavigateAsync("/");
                            await reviewer.Screen.NavigateAsync("/");
                            var options = new ScreenScreenshotOptions { Timeout = TimeSpan.FromSeconds(1) };
                            await Expect.That(session.Screen).ToHaveScreenshotAsync(options);
                            await Expect.That(reviewer.Screen).ToHaveScreenshotAsync(options);
                            await Expect.That(reviewer.Screen).ToHaveScreenshotAsync(options);
                            await Expect.That(reviewer.Screen).ToHaveScreenshotAsync("reviewer-home.png", options);
                            await reviewer.CloseAsync();
                            var again = await context.CreateAsync(new ContextOptions { Name = "reviewer" });
                            await again.Screen.NavigateAsync("/");
                            await Expect.That(again.Screen).ToHaveScreenshotAsync(options);
                        })],
                    EngineHandle = engine.Handle,
                    Env = new Dictionary<string, string?> { ["CI"] = "", ["E2E_UPDATE_SNAPSHOTS"] = "1" },
                }
            );
            var attempt = RunProject.ResultByTitle(outcome, "Both users see the counter").Attempts[0];
            Assert.Null(attempt.Error);
            Assert.Equal(E2E.Reports.AttemptStatus.Passed, attempt.Status);
            var written = Directory
                .EnumerateFiles(snapshots)
                .Select(file => Path.GetFileName(file))
                .Order(StringComparer.Ordinal)
                .ToList();
            var suffix = "-web-" + ScreenshotContext.OperatingSystemName() + ".png";
            Assert.Equal(
                [
                    "both-users-see-the-counter--reviewer-1" + suffix,
                    "both-users-see-the-counter--reviewer-2" + suffix,
                    // The second context of the name counts from 1 again, in files of its own.
                    "both-users-see-the-counter--reviewer~2-1" + suffix,
                    "both-users-see-the-counter-1" + suffix,
                    "reviewer-home" + suffix,
                ],
                written
            );
            Assert.Equal(
                [null, "Reviewer", "Reviewer", "Reviewer", "reviewer"],
                attempt.Steps.Where(step => step.Api == "expect.toHaveScreenshot").Select(step => step.Actor).ToList()
            );
        }
        finally
        {
            project.Cleanup();
            if (Directory.Exists(snapshots))
            {
                Directory.Delete(snapshots, recursive: true);
            }
        }
    }
}

// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.NUnit.Tests.McpTestRun;

/// <summary>
/// <c>describe('a soft check and the replay cache')</c> of <c>tests/integration/mcp-test-run.test.ts</c> (e2e-inc/e2e#3929). It runs
/// <see cref="NUnitSessionTestRunner"/> with the host's config, the seam <c>e2e mcp</c> hands the config it loaded through, as
/// <see cref="TheReplayCacheTests"/> does. Partial: upstream's open reads <c>ASSERTION_FAILED</c>, and the NUnit runner reports its own <c>TEST_FAILED</c>.
/// </summary>
public sealed class ASoftCheckAndTheReplayCacheTests
{
    private const string Instruction = "increment the counter twice";

    [Test]
    [NonParallelizable]
    public async Task Partial_records_no_step_a_soft_check_failed_on_although_a_later_check_passed()
    {
        var directory = Path.Combine(Path.GetTempPath(), "e2e-session-soft-cache", Guid.NewGuid().ToString("n"));
        var name = typeof(SoftCheckFixture).FullName + "." + nameof(SoftCheckFixture.Increments_the_counter);
        var model = new ScriptedModel(request =>
        {
            var tapped = request.Messages.Count(message =>
                message.Role == "tool" && message.Content!.Contains("Tapped", StringComparison.Ordinal)
            );
            return tapped >= 2
                ? ModelResponses.Done("passed", "The counter shows 2.")
                : ModelResponses.Tap("button", "Increment");
        });
        var host = E2EConfig
            .Parse("""{ "cache": { "mode": "read-write", "dir": ".e2e/cache" } }""", directory, _ => null)
            .WithModel(model);
        Directory.CreateDirectory(directory);
        try
        {
            var outcome = await new NUnitSessionTestRunner().RunAsync(
                typeof(SoftCheckFixture).Assembly,
                name,
                CancellationToken.None,
                host
            );
            Assert.That(outcome, Is.Not.Null);
            await using (var closing = outcome!)
            {
                // NUnit reports a soft failure as its own assertion result, so the outcome names the matcher where upstream has ASSERTION_FAILED.
                Assert.That(outcome!.Failure?.Message, Does.Contain("expect.toHaveText failed"));
                outcome.Session!.Complete(outcome.Failure);
            }

            var cache = Path.Combine(directory, ".e2e", "cache");
            Assert.That(Directory.Exists(cache) ? Directory.GetFiles(cache) : [], Is.Empty);
            Assert.That(model.CallCount, Is.GreaterThan(0));
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    /// <summary>The test <see cref="ASoftCheckAndTheReplayCacheTests"/> runs: its own config turns the cache off and names no model, so only the host's applies.</summary>
    [Explicit("Run by ASoftCheckAndTheReplayCacheTests")]
    public sealed class SoftCheckFixture : E2ETest
    {
        private static readonly E2EConfig FixtureConfig = E2EConfig.Parse(
            """{ "cache": { "mode": "off" } }""",
            Path.GetTempPath(),
            _ => null
        );

        protected override E2EConfig Config => FixtureConfig;

        protected override string? BaseUrl => E2E.Playground.Testbed.Url;

        [Test]
        public async Task Increments_the_counter()
        {
            await Screen.NavigateAsync("/speed");
            await Agent.ActAsync(Instruction);
            await Expect.Soft(Screen.GetByLabel("Count")).ToHaveTextAsync("3", timeout: TimeSpan.FromMilliseconds(500));
            await Expect.That(Screen.GetByLabel("Count")).ToBeVisibleAsync();
        }
    }
}

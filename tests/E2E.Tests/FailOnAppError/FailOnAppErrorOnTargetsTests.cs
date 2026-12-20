// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using static E2E.Tests.FailOnAppError.FailOnAppErrorKit;

namespace E2E.Tests.FailOnAppError;

/// <summary>
/// Upstream's <c>describe('failOnAppError on targets')</c> (<c>packages/e2e/tests/integration/fail-on-app-error.test.ts</c>): the
/// multi-target in-memory run pairs every test with each target it runs on. The <c>launch()</c> refusal is
/// <see cref="AppErrors.ContextReportsNoErrors"/>'s, the port's <c>Context.CreateAsync</c> counterpart.
/// </summary>
public sealed class FailOnAppErrorOnTargetsTests
{
    private static readonly InMemoryTest[] TargetSuite =
    [
        new("throws", session => session.Screen.NavigateAsync("/boom")),
        new("asks for it", session => session.Screen.NavigateAsync("/boom")) { FailOnAppError = true },
        new("opts out", session => session.Screen.NavigateAsync("/boom")) { FailOnAppError = false },
    ];

    private static Dictionary<string, InMemoryTargetEngine> Targets(bool errors) =>
        new(StringComparer.Ordinal)
        {
            ["plain"] = new(Handle: new ThrowingEngine(errors: errors).Handle),
            ["strict"] = new(Handle: new ThrowingEngine(errors: errors).Handle),
        };

    private const string TargetsConfig = """
        {
          "cache": "off",
          "targets": [
            { "name": "plain", "app": { "url": "https://counter.test" } },
            { "name": "strict", "app": { "url": "https://counter.test" }, "failOnAppError": true }
          ]
        }
        """;

    [Fact]
    public async Task Is_off_unless_asked_a_targets_own_wins_over_the_config_and_a_tests_over_both()
    {
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = TargetSuite,
                    TargetEngines = Targets(errors: true),
                    Config = TargetsConfig,
                    BaseUrl = "https://counter.test",
                }
            );

            Assert.Equal(
                [
                    "plain asks for it APP_ERROR",
                    "plain opts out passed",
                    "plain throws passed",
                    "strict asks for it APP_ERROR",
                    "strict opts out passed",
                    "strict throws APP_ERROR",
                ],
                Summary(outcome)
            );
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Fails_each_attempt_that_asks_it_of_a_handle_that_reports_no_errors_naming_the_test_and_the_target()
    {
        const string noErrors = "reports no uncaught app errors: the handle it opened declares no errors, and";
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = TargetSuite,
                    TargetEngines = Targets(errors: false),
                    Config = TargetsConfig,
                    BaseUrl = "https://counter.test",
                }
            );

            Assert.Equal(2, outcome.ExitCode);
            Assert.Equal(
                [
                    "plain asks for it UNSUPPORTED_CAPABILITY",
                    "plain opts out passed",
                    "plain throws passed",
                    "strict asks for it UNSUPPORTED_CAPABILITY",
                    "strict opts out passed",
                    "strict throws UNSUPPORTED_CAPABILITY",
                ],
                Summary(outcome)
            );
            Assert.Equal(
                $"target \"plain\" (engine fake) {noErrors} test \"asks for it\" in tests/act.e2e turns failOnAppError on in its own or its group's options; turn it off there, or keep the test off this target with its targets or platforms option",
                ErrorOf(outcome, "plain", "asks for it")?.Message
            );
            Assert.Equal(
                $"target \"strict\" (engine fake) {noErrors} failOnAppError is on for it in the config; set failOnAppError on the targets whose engine reports errors instead, or failOnAppError: false on this one",
                ErrorOf(outcome, "strict", "throws")?.Message
            );
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Refuses_a_launch_of_a_client_on_a_target_whose_handle_reports_no_errors_and_allows_it_with_the_option_off()
    {
        InMemoryTest[] tests =
        [
            new("launches a silent client", async session =>
                await session.Context.Context!.CreateAsync(
                    new ContextOptions { Name = "silent-client", Target = "silent" }
                )
            )
            {
                Targets = ["reporting"],
            },
            new("launches it with the option off", async session =>
            {
                var made = await session.Context.Context!.CreateAsync(
                    new ContextOptions { Name = "silent-client", Target = "silent" }
                );
                await made.CloseAsync();
            }) { Targets = ["reporting"], FailOnAppError = false },
        ];
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = tests,
                    TargetEngines = new Dictionary<string, InMemoryTargetEngine>(StringComparer.Ordinal)
                    {
                        ["reporting"] = new(Handle: new ThrowingEngine().Handle),
                        ["silent"] = new(Handle: new ThrowingEngine(errors: false).Handle),
                    },
                    Config = """
                    {
                      "cache": "off",
                      "targets": [
                        { "name": "reporting", "app": { "url": "https://counter.test" }, "failOnAppError": true },
                        { "name": "silent", "app": { "url": "https://counter.test" } }
                      ]
                    }
                    """,
                    BaseUrl = "https://counter.test",
                }
            );

            var refused = ResultOf(outcome, "reporting", "launches a silent client").Attempts[0].Error;
            Assert.Equal("UNSUPPORTED_CAPABILITY", refused?.Code);
            Assert.Contains(
                "opened context \"silent-client\" on target \"silent\" (engine fake), which reports no uncaught app errors",
                refused?.Message
            );
            Assert.Equal(
                E2E.Reports.ResultStatus.Passed,
                ResultOf(outcome, "reporting", "launches it with the option off").Status
            );
        }
        finally
        {
            project.Cleanup();
        }
    }
}

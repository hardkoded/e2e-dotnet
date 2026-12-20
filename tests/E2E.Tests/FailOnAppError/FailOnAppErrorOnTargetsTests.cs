// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using static E2E.Tests.FailOnAppError.FailOnAppErrorKit;

namespace E2E.Tests.FailOnAppError;

/// <summary>
/// Upstream's <c>describe('failOnAppError on targets')</c> (<c>packages/e2e/tests/integration/fail-on-app-error.test.ts</c>), partial: the port's
/// in-memory runner runs one target at a time, so each target's precedence and silent-target refusal is checked on a run of its own. The
/// <c>launch()</c> refusal is <see cref="AppErrors.ContextReportsNoErrors"/>'s, the port's <c>Context.CreateAsync</c> counterpart.
/// </summary>
public sealed class FailOnAppErrorOnTargetsTests
{
    [Fact]
    public async Task Partial_Fails_each_attempt_that_asks_it_of_a_handle_that_reports_no_errors_naming_the_test_and_the_target()
    {
        const string noErrors =
            "target \"web\" (engine fake) reports no uncaught app errors: the handle it opened declares no errors, and";
        InMemoryTest[] tests =
        [
            new("asks for it", session => session.Screen.NavigateAsync("/boom")) { FailOnAppError = true },
            new("opts out", session => session.Screen.NavigateAsync("/boom")) { FailOnAppError = false },
            new("throws", session => session.Screen.NavigateAsync("/boom")),
        ];
        var project = RunProject.CreateProject();
        try
        {
            var plain = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = tests,
                    EngineHandle = new ThrowingEngine(errors: false).Handle,
                    Config = """{ "cache": "off", "failOnAppError": false }""",
                    BaseUrl = "https://counter.test",
                }
            );
            Assert.Equal(
                $"{noErrors} test \"asks for it\" in tests/act.e2e turns failOnAppError on in its own or its group's options; turn it off there, or keep the test off this target with its targets or platforms option",
                ErrorOf(plain, "asks for it")?.Message
            );
            Assert.Equal("UNSUPPORTED_CAPABILITY", ErrorOf(plain, "asks for it")?.Code);
            Assert.Equal(E2E.Reports.ResultStatus.Passed, RunProject.ResultByTitle(plain, "opts out").Status);
            Assert.Equal(E2E.Reports.ResultStatus.Passed, RunProject.ResultByTitle(plain, "throws").Status);

            var strict = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = tests,
                    EngineHandle = new ThrowingEngine(errors: false).Handle,
                    Config = """{ "cache": "off", "failOnAppError": true }""",
                    BaseUrl = "https://counter.test",
                }
            );
            Assert.Equal(
                $"{noErrors} test \"asks for it\" in tests/act.e2e turns failOnAppError on in its own or its group's options; turn it off there, or keep the test off this target with its targets or platforms option",
                ErrorOf(strict, "asks for it")?.Message
            );
            Assert.Equal(
                $"{noErrors} failOnAppError is on for it in the config; set failOnAppError on the targets whose engine reports errors instead, or failOnAppError: false on this one",
                ErrorOf(strict, "throws")?.Message
            );
            Assert.Equal(E2E.Reports.ResultStatus.Passed, RunProject.ResultByTitle(strict, "opts out").Status);
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Partial_Is_off_unless_asked_a_targets_own_wins_over_the_config_and_a_tests_over_both()
    {
        InMemoryTest[] tests =
        [
            new("default", session => session.Screen.NavigateAsync("/boom")),
            new("opts out", session => session.Screen.NavigateAsync("/boom")) { FailOnAppError = false },
            new("turns on", session => session.Screen.NavigateAsync("/boom")) { FailOnAppError = true },
        ];
        var project = RunProject.CreateProject();
        try
        {
            // The target opts out, the config asks for it: the target wins by default, and a test can still turn it on.
            var targetOff = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = tests,
                    EngineHandle = new ThrowingEngine().Handle,
                    Config =
                        """{ "cache": "off", "failOnAppError": true, "targets": [{ "name": "web", "app": { "url": "https://counter.test" }, "failOnAppError": false }] }""",
                    BaseUrl = "https://counter.test",
                }
            );
            Assert.Equal(E2E.Reports.ResultStatus.Passed, RunProject.ResultByTitle(targetOff, "default").Status);
            Assert.Equal(E2E.Reports.ResultStatus.Passed, RunProject.ResultByTitle(targetOff, "opts out").Status);
            Assert.Equal("APP_ERROR", ErrorOf(targetOff, "turns on")?.Code);

            // The target asks for it, the config does not: the target wins, and a test can turn it off.
            var targetOn = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = tests,
                    EngineHandle = new ThrowingEngine().Handle,
                    Config =
                        """{ "cache": "off", "failOnAppError": false, "targets": [{ "name": "web", "app": { "url": "https://counter.test" }, "failOnAppError": true }] }""",
                    BaseUrl = "https://counter.test",
                }
            );
            Assert.Equal("APP_ERROR", ErrorOf(targetOn, "default")?.Code);
            Assert.Equal(E2E.Reports.ResultStatus.Passed, RunProject.ResultByTitle(targetOn, "opts out").Status);
            Assert.Equal("APP_ERROR", ErrorOf(targetOn, "turns on")?.Code);
        }
        finally
        {
            project.Cleanup();
        }
    }
}

// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.RegularExpressions;
using E2E.Cli.Mcp;
using E2E.Cli.Session;
using E2E.Engine;

namespace E2E.NUnit.Tests.FailOnAppError;

/// <summary>
/// The <c>failOnAppError</c> MCP tests (upstream's <c>fail-on-app-error.test.ts</c> MCP cases): an app error fails an opening in the body, and
/// teardown or close-time errors surface as <c>Cleanup (afterEach)</c> lines at <c>close_session</c>.
/// </summary>
public sealed class FailOnAppErrorInE2eMcpOpenSessionTestTests
{
    [Test]
    public async Task Fails_the_test_when_its_body_ends_and_reports_what_the_app_threw_after_it_at_close_session_a_client_the_test_left_open_closing_included()
    {
        var dir = Directory.CreateTempSubdirectory("e2e-fail-on-app-error-").FullName;
        var sessions = AppErrorsHost(dir);
        var fixture = typeof(FailOnAppErrorSessionFixture).FullName!;
        try
        {
            var throws = fixture + ".Throws";
            var opened = await sessions.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Test = throws });
            Assert.That(
                opened.Text.Split('\n')[0],
                Does.Match("^Test \"" + Regex.Escape(throws) + "\" failed after \\S+; \\d+ steps? ran\\.$")
            );
            Assert.That(
                opened.Text,
                Does.Contain(
                    "\nAPP_ERROR: the app threw an error nothing caught, and failOnAppError is on: \"TypeError: failed /boom\"."
                )
            );
            await sessions.CloseAsync("done");

            foreach (var (method, title) in new[] { ("Opts_out", "opts out"), ("Stays_quiet", "stays quiet") })
            {
                var quietName = fixture + "." + method;
                var quiet = await sessions.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Test = quietName });
                Assert.That(quiet.Text, Does.StartWith("Test \"" + quietName + "\" ended without failing"));
                var closed = await sessions.CloseAsync("done");
                Assert.That(closed.Text, Does.Not.Contain("APP_ERROR"));
            }

            var teardown = fixture + ".Throws_in_afterEach";
            var teardownOpened = await sessions.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Test = teardown });
            Assert.That(teardownOpened.Text, Does.StartWith("Test \"" + teardown + "\" ended without failing"));
            Assert.That(
                (await sessions.CloseAsync("done")).Text,
                Does.Contain(
                    "Cleanup (afterEach): APP_ERROR: the app threw an error nothing caught, and failOnAppError is on: \"TypeError: failed /boom-teardown\"."
                )
            );

            var leftOpen = fixture + ".Leaves_a_client_open";
            var leftOpened = await sessions.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Test = leftOpen });
            Assert.That(leftOpened.Text, Does.StartWith("Test \"" + leftOpen + "\" ended without failing"));
            Assert.That(
                (await sessions.CloseAsync("done")).Text,
                Does.Contain(
                    "Cleanup (afterEach): APP_ERROR: the app threw an error nothing caught, and failOnAppError is on: \"TypeError: thrown as it closed\"."
                )
            );
        }
        finally
        {
            await sessions.CloseAllAsync("done");
            sessions.Dispose();
            Directory.Delete(dir, recursive: true);
        }
    }

    [Test]
    public async Task Refuses_a_test_that_asks_it_of_a_handle_that_reports_no_errors_once_the_handle_opens()
    {
        var dir = Directory.CreateTempSubdirectory("e2e-fail-on-app-error-silent-").FullName;
        var sessions = AppErrorsHost(dir, FailOnAppErrorEngine.Create(errors: false));
        var fixture = typeof(FailOnAppErrorSessionFixture).FullName!;
        try
        {
            var refused = await Assert.ThrowsAsync<ConfigurationException>(async () =>
                await sessions.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Test = fixture + ".Stays_quiet" })
            );
            Assert.That(refused!.Code, Is.EqualTo("UNSUPPORTED_CAPABILITY"));
            Assert.That(
                refused.Message,
                Is.EqualTo(
                    "target \"throwing\" (engine fake) reports no uncaught app errors: the handle it opened declares no errors, and failOnAppError is on for it in the config; set failOnAppError on the targets whose engine reports errors instead, or failOnAppError: false on this one"
                )
            );

            var optsOut = fixture + ".Opts_out";
            var opened = await sessions.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Test = optsOut });
            Assert.That(opened.Text, Does.StartWith("Test \"" + optsOut + "\" ended without failing"));
            await sessions.CloseAsync("done");
        }
        finally
        {
            await sessions.CloseAllAsync("done");
            sessions.Dispose();
            Directory.Delete(dir, recursive: true);
        }
    }

    private static SessionHost AppErrorsHost(string dir, Engine<object>? engine = null)
    {
        var config =
            """{ "testAssembly": """
            + JsonSerializer.Serialize(typeof(FailOnAppErrorInE2eMcpOpenSessionTestTests).Assembly.Location)
            + """, "targets": [{ "name": "throwing", "platform": "web", "app": { "url": """
            + JsonSerializer.Serialize(E2E.Playground.Testbed.Url)
            + """ } }] }""";
        return new SessionHost(
            new SessionHostOptions
            {
                LocateConfig = _ => Path.Combine(dir, "e2e.config.json"),
                LoadConfig = _ =>
                {
                    var loaded = E2EConfig.Parse(config, dir, _ => null);
                    return Task.FromResult(engine is null ? loaded : loaded.WithTarget("throwing", engine));
                },
                Log = (_, _) => { },
            }
        );
    }
}

/// <summary>The tests that see an app error fail an MCP session, in its body, in an <c>afterEach</c>, or as a client it left open closes.</summary>
[Explicit("Run by FailOnAppErrorInE2eMcpOpenSessionTestTests")]
public sealed class FailOnAppErrorSessionFixture : E2ETest
{
    private static readonly E2EConfig FixtureConfig = E2EConfig.Parse(
        """
        {
          "cache": { "mode": "off" },
          "failOnAppError": true,
          "targets": [{ "name": "throwing", "platform": "web", "app": { "url": "https://counter.test" } }]
        }
        """,
        AppContext.BaseDirectory,
        _ => null
    );

    protected override E2EConfig Config => FixtureConfig;

    protected override string? BaseUrl => E2E.Playground.Testbed.Url;

    protected override IEngineDefinition? CreateEngineDefinition() =>
        SessionHandover.HostTarget?.Engine ?? FailOnAppErrorEngine.Create();

    [Test]
    public async Task Throws() => await Screen.NavigateAsync("/boom");

    [Test]
    [FailOnAppError(false)]
    public async Task Opts_out() => await Screen.NavigateAsync("/boom");

    [Test]
    public async Task Stays_quiet() => await Screen.NavigateAsync("/quiet");

    [Test]
    public async Task Throws_in_afterEach() => await Screen.NavigateAsync("/quiet");

    [TearDown]
    public async Task Navigates_to_a_throwing_page()
    {
        if (global::NUnit.Framework.TestContext.CurrentContext.Test.Name == nameof(Throws_in_afterEach))
        {
            await Screen.NavigateAsync("/boom-teardown");
        }
    }

    [Test]
    public async Task Leaves_a_client_open()
    {
        await Screen.NavigateAsync("/quiet");
        var made = await Context.Context!.CreateAsync(new ContextOptions { Name = "left-open" });
        await made.Screen.NavigateAsync("/throws-on-close");
    }
}

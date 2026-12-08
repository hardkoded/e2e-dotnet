// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;

namespace E2E.Tests.FixtureRuntime;

/// <summary>
/// Upstream's <c>describe('explicit fixture operations')</c> in <c>fixture-runtime.test.ts</c>. Its other <c>it</c>s declare a contributed
/// fixture through <c>context.fixture(...)</c>, which the port does not have: its fixtures record their steps through
/// <see cref="EngineFixtureContext"/>, so they are not ported.
/// <para>
/// Skipped on purpose (.NET-only divergence, decided by the user, #1197; documented in COMPATIBILITY.md): which tests a fixture's steps
/// group under belongs to the test client, so no <c>context.fixture</c> and no new public API.
/// <list type="bullet">
/// <item>preserves mutable state, identity, and private-field receivers</item>
/// <item>wraps live namespaces once while preserving their getters and setters</item>
/// <item>opens the step before invoking a method, preserves sync accessors, and verifies contributed assertions</item>
/// <item>rejects a factory that returns a surface it did not declare through context.fixture</item>
/// <item>rejects a factory that returns a surface another fixture declared</item>
/// </list>
/// </para>
/// </summary>
public sealed class ExplicitFixtureOperationsTests
{
    // Partial: the port's fixture calls RunOperationAsync itself (no declared operations), and the engine error comes from the call's body.
    [Fact]
    public async Task Partial_Maps_an_EngineError_a_contributed_method_throws_onto_the_runner_taxonomy_and_leaves_other_errors_as_thrown()
    {
        var engine = new GadgetEngine();
        await using var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(engine),
                BaseUrl = "https://gadget.test",
                TestTitle = "gadget",
                CacheEnabled = false,
            }
        );
        var context = engine.Context!;

        var lost = await Assert.ThrowsAsync<TestException>(() =>
            Run(context, "gadget.lost", "", new EngineException("INVALID_STATE", "appstate requires an active session"))
        );
        Assert.Equal(("APP_NOT_OPEN", "appstate requires an active session"), (lost.Code, lost.Message));

        var slow = await Assert.ThrowsAsync<TestException>(() =>
            Run(context, "gadget.slow", "", new EngineException("OPERATION_TIMEOUT", "appstate timed out"))
        );
        Assert.Equal(("ACTION_FAILED", "operation timed out in gadget.slow"), (slow.Code, slow.Message));

        var wait = await Assert.ThrowsAsync<TestException>(() =>
            Run(
                context,
                "gadget.wait",
                JsonSerializer.Serialize("foo.css"),
                new EngineException("OPERATION_TIMEOUT", "wait timed out")
            )
        );
        Assert.Equal(("ACTION_FAILED", "operation timed out in gadget.wait \"foo.css\""), (wait.Code, wait.Message));

        var denied = await Assert.ThrowsAsync<TestException>(() =>
            Run(context, "gadget.denied", "", new TestException("POLICY_DENIED", "no"))
        );
        Assert.Equal("POLICY_DENIED", denied.Code);

        var plain = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Run(context, "gadget.plain", "", new InvalidOperationException("plain failure"))
        );
        Assert.Equal("plain failure", plain.Message);
    }

    // Partial: upstream's `verifies contributed assertions` declares the fixture through context.fixture; the port's fixture passes `verifies` itself.
    [Fact]
    public async Task Partial_A_passing_assertion_or_a_verifies_operation_verifies_the_steps_before_it_and_a_resource_does_not()
    {
        var engine = new GadgetEngine();
        await using var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(engine),
                BaseUrl = "https://gadget.test",
                TestTitle = "gadget",
                CacheEnabled = false,
            }
        );
        var context = engine.Context!;
        var steps = session.Recorder;

        await context.RunOperationAsync(StepKind.Resource, "gadget.attach", "", () => Task.FromResult(true));
        Assert.Equal(-1, steps.LastVerifiedStepIndex);

        await context.RunOperationAsync(StepKind.Assertion, "gadget.toBeReady", "", () => Task.FromResult(true));
        var afterAssertion = steps.LastVerifiedStepIndex;
        Assert.True(afterAssertion >= 0);

        await context.RunOperationAsync(StepKind.Resource, "gadget.wait", "", () => Task.FromResult(true));
        Assert.Equal(afterAssertion, steps.LastVerifiedStepIndex);

        await context.RunOperationAsync(StepKind.Resource, "gadget.waitForURL", "", () => Task.FromResult(true), true);
        Assert.True(steps.LastVerifiedStepIndex > afterAssertion);
    }

    // Partial: a value that is not an e2e locator (upstream passes `{}`) cannot be written against the port's `Locator` parameter.
    [Fact]
    public async Task Partial_Reads_the_expression_behind_a_locator_of_this_screen_and_refuses_anything_else_naming_the_api()
    {
        var engine = new GadgetEngine();
        await using var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(engine),
                BaseUrl = "https://gadget.test",
                TestTitle = "gadget",
                CacheEnabled = false,
            }
        );
        var row = session.Screen.GetByRole("row");
        Assert.Same(row.Query, engine.Context!.ExpressionOf("gadget.scope", row));

        var otherEngine = new GadgetEngine();
        await using var other = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(otherEngine),
                BaseUrl = "https://gadget.test",
                TestTitle = "gadget",
                CacheEnabled = false,
            }
        );
        var foreign = Assert.Throws<TestException>(() =>
            engine.Context!.ExpressionOf("gadget.scope", other.Screen.GetByRole("row"))
        );
        Assert.Equal("INVALID_LOCATOR", foreign.Code);
        Assert.Contains(
            "gadget.scope requires a locator made by this screen",
            foreign.Message,
            StringComparison.Ordinal
        );
    }

    // .NET-only: upstream's `app` fixture goes through the same recorder as a contributed fixture; the port's App records its steps itself.
    [Fact]
    public async Task App_steps_map_the_engine_error_the_session_throws_with_the_operation_in_the_message()
    {
        var engine = new GadgetEngine { OpenFailure = new EngineException("OPERATION_TIMEOUT", "open timed out") };
        await using var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(engine),
                BaseUrl = "https://gadget.test",
                TestTitle = "gadget",
                CacheEnabled = false,
            }
        );
        var timeout = await Assert.ThrowsAsync<TestException>(() => session.App.OpenAsync("/orders"));
        Assert.Equal(("ACTION_FAILED", "operation timed out in app.open /orders"), (timeout.Code, timeout.Message));

        engine.OpenFailure = new EngineException("INVALID_STATE", "no open app");
        var closed = await Assert.ThrowsAsync<TestException>(() => session.App.OpenAsync());
        Assert.Equal("APP_NOT_OPEN", closed.Code);

        engine.OpenFailure = new EngineException("CANCELLED", "cancelled by the caller");
        var cancelled = await Assert.ThrowsAsync<EngineException>(() => session.App.OpenAsync());
        Assert.Equal(("CANCELLED", "operation cancelled"), (cancelled.Code, cancelled.Message));
    }

    // .NET-only: Browser.OnDialogAsync and the download waits ask for the browser session inside their step, so a missing one is the
    // configuration error GotoAsync reports, not a raw EngineException.
    [Fact]
    public async Task Browser_calls_that_need_a_browser_engine_report_a_configuration_error_inside_their_step()
    {
        await using var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(new GadgetEngine()),
                BaseUrl = "https://gadget.test",
                TestTitle = "gadget",
                CacheEnabled = false,
            }
        );
        var dialog = await Assert.ThrowsAsync<ConfigurationException>(() =>
            session.Browser.OnDialogAsync(DialogHandler.Accept)
        );
        var download = await Assert.ThrowsAsync<ConfigurationException>(() =>
            session.Browser.WaitForDownloadAsync(() => Task.CompletedTask)
        );
        var downloads = await Assert.ThrowsAsync<ConfigurationException>(() =>
            session.Browser.WaitForDownloadsAsync(() => Task.CompletedTask, 1)
        );
        Assert.All([dialog, download, downloads], error => Assert.Equal("UNSUPPORTED_CAPABILITY", error.Code));
        Assert.Equal(
            ["browser.onDialog", "browser.waitForDownload", "browser.waitForDownloads"],
            session.StepRecords.Select(step => step.Api)
        );
    }

    private static Task Run(EngineFixtureContext context, string api, string label, Exception failure) =>
        context.RunOperationAsync<bool>(StepKind.Resource, api, label, () => Task.FromException<bool>(failure));

    private sealed class GadgetEngine : IEngine
    {
        public EngineFixtureContext? Context { get; set; }

        public Exception? OpenFailure { get; set; }

        public string Platform => "fake";

        public string? FixtureName => "gadget";

        public string Version => "1";

        public EngineCapabilities Capabilities => EngineCapabilities.None;

        public Task<IEngineSession> StartAsync(EngineStartOptions options, CancellationToken cancellationToken) =>
            Task.FromResult<IEngineSession>(new Session(this));

        private sealed class Session(GadgetEngine engine) : IEngineSession, IEngineFixtureHost
        {
            public string Route => "/";

            public Task OpenAsync(string url, CancellationToken cancellationToken) =>
                engine.OpenFailure is { } failure ? Task.FromException(failure) : Task.CompletedTask;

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

            public Task<Observation> ObserveAsync(CancellationToken cancellationToken) =>
                Task.FromResult(new Observation { Route = "/", Roots = [] });

            public Task PerformAsync(SemanticNode node, LocatorAction action, CancellationToken cancellationToken) =>
                Task.CompletedTask;

            public Task PressAsync(string key, CancellationToken cancellationToken) => Task.CompletedTask;

            public void CreateFixtures(EngineFixtureContext context) => engine.Context = context;

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}

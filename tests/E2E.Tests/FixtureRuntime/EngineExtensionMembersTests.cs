// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.FixtureRuntime;

/// <summary>
/// Upstream: packages/e2e/tests/unit/fixture-runtime.test.ts, <c>describe('engine extension members')</c>. An engine's
/// <see cref="EngineSessionHandle.Extend"/> adds its members to the test's context; a C# context takes none at run time, so a test reads them as
/// <c>context.Members&lt;T&gt;()</c> where upstream reads a property of <c>fixtures.context</c>, and <c>Expect.Of&lt;T&gt;(member)</c> where upstream
/// calls <c>expect(member)</c>. The engine is a fake over <see cref="EngineSpec.Extend"/>, which <see cref="EngineHandleBridge"/> hands the attempt as
/// the handle's <c>Extend</c> until the in-tree engines are handles themselves.
/// Not portable: the refusal of <c>customLocator({} as Screen, ...)</c> and of <c>{ within: {} as Locator }</c> (a C# <see cref="Screen"/> and
/// <see cref="Locator"/> are always ones e2e made), and the invalid viewports <c>640.5 x 480</c> and <c>640 x 480.5</c> (the dimensions are integers).
/// </summary>
public sealed class EngineExtensionMembersTests
{
    private sealed class Gadget
    {
        public Func<object> Accessor { get; init; } = () => new { Direct = true };

        public Func<Task> Attach { get; init; } = () => Task.CompletedTask;

        public Func<Task> Fail { get; init; } = () => Task.CompletedTask;
    }

    private sealed class Surface
    {
        public Func<Task> ToBeReady { get; init; } = () => Task.CompletedTask;
    }

    /// <summary>An engine whose <c>Extend</c> adds what <paramref name="members"/> builds with its step factory to the context.</summary>
    private static EngineHandle Extended(Func<EngineStepFactory, object> members) =>
        EngineManifest.DefineEngine(
            new EngineSpec
            {
                AppIdentity = (_, _) => "test-app",
                Name = "fake",
                Version = "1",
                Platform = "fake",
                Observe = (_, _) =>
                    Task.FromResult(EngineHandleWrap.SnapshotOf(new Observation { Route = "/", Roots = [] })),
                Extend = (step, _) => new EngineExtension { Context = members(step) },
            }
        );

    private static Task<E2ESession> RuntimeAsync(
        EngineHandle engine,
        TimeSpan? actionTimeout = null,
        TimeSpan? assertionTimeout = null
    ) =>
        E2ESession.StartAsync(
            new E2ESessionOptions
            {
                EngineHandle = engine,
                TestTitle = "engine extension members",
                CacheEnabled = false,
                ActionTimeout = actionTimeout ?? E2EDefaults.ActionTimeout,
                AssertionTimeout = assertionTimeout ?? E2EDefaults.AssertionTimeout,
            }
        );

    private static T Read<T>(E2ESession session)
        where T : class => session.Context.Context!.Members<T>();

    [Fact]
    public async Task Records_a_step_per_member_call_keeps_plain_members_as_they_are_and_verifies_an_expectable_assertion()
    {
        Func<object> accessor = () => new { Direct = true };
        var engine = Extended(step =>
        {
            var ready = step.Step<object?>(new EngineStepOptions { Name = "expect.toBeReady", Assertion = true }, _ =>
                Task.FromResult<object?>(null)
            );
            var surface = new Surface { ToBeReady = () => ready() };
            return EngineExtend.Expectable(
                new Gadget
                {
                    Accessor = accessor,
                    Attach = () =>
                        step.Step<object?>(new EngineStepOptions { Name = "gadget.attach" }, _ =>
                            Task.FromResult<object?>(null)
                        )(),
                    Fail = () =>
                        step.Step<object?>(new EngineStepOptions { Name = "gadget.fail" }, _ =>
                            throw new InvalidOperationException("synchronous failure")
                        )(),
                },
                () => surface
            );
        });
        await using var session = await RuntimeAsync(engine);
        var gadget = Read<Gadget>(session);

        Assert.Same(accessor, gadget.Accessor);
        await gadget.Attach();
        Assert.Equal(("gadget.attach", StepStatus.Passed), (session.StepRecords[0].Api, session.StepRecords[0].Status));
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(gadget.Fail);
        Assert.Equal("synchronous failure", failure.Message);
        await Expect.Of<Surface>(gadget).ToBeReady();
        Assert.Equal(2, session.Recorder.LastVerifiedStepIndex);
        Assert.Equal(
            [StepStatus.Passed, StepStatus.Failed, StepStatus.Passed],
            session.StepRecords.Select(step => step.Status)
        );
    }

    [Fact]
    public async Task Partial_Builds_a_custom_locator_on_a_screen_e2e_made_and_refuses_anything_else_naming_the_api()
    {
        await using var session = await RuntimeAsync(Extended(_ => new object()));
        var frame = WebLocators.FrameNode("#pay", session.Screen.GetByRole("button").Query);

        var locator = EngineExtend.CustomLocator(session.Screen, frame);

        Assert.Equal(frame, locator.Query);
        // A screen of the port is always one e2e made: the refusal upstream tests (`{}` as a screen) cannot be written.
    }

    [Fact]
    public async Task Snapshots_only_reportable_viewport_fields_before_running_an_engine_step()
    {
        var size = new Size
        {
            Width = 640,
            Height = 480,
            Scale = 1.5,
        };
        var engine = Extended(step => new Gadget
        {
            Attach = () =>
                step.Step<object?>(
                    new EngineStepOptions
                    {
                        Name = "gadget.resize",
                        Viewport = _ => new EngineStepViewport(size.Width, size.Height, size.Scale),
                    },
                    _ =>
                    {
                        size.Height = 600;
                        return Task.FromResult<object?>(null);
                    }
                )(),
        });
        await using var session = await RuntimeAsync(engine);
        var resize = Read<Gadget>(session).Attach;

        var pending = resize();
        size.Width = 800;
        await pending;

        Assert.Equal(new StepViewport(640, 480, 1.5), session.StepRecords[0].Viewport);
    }

    [Fact]
    public async Task Keeps_the_step_result_when_its_viewport_callback_throws()
    {
        var engine = Extended(step =>
        {
            var resize = step.Step(
                new EngineStepOptions
                {
                    Name = "gadget.resize",
                    Viewport = _ => throw new InvalidOperationException("unavailable"),
                },
                _ => Task.FromResult("done")
            );
            return new Gadget { Accessor = () => resize().GetAwaiter().GetResult() };
        });
        await using var session = await RuntimeAsync(engine);

        Assert.Equal("done", Read<Gadget>(session).Accessor());
        Assert.Null(session.StepRecords[0].Viewport);
    }

    [Theory]
    [InlineData(0, 480, 1.0)]
    [InlineData(640, 0, 1.0)]
    [InlineData(640, 480, 0.0)]
    [InlineData(640, 480, double.PositiveInfinity)]
    [InlineData(640, 480, double.NaN)]
    public async Task Omits_an_invalid_engine_viewport_from_a_successful_step(int width, int height, double scale)
    {
        var engine = Extended(step => new Gadget
        {
            Attach = () =>
                step.Step<object?>(
                    new EngineStepOptions
                    {
                        Name = "gadget.resize",
                        Viewport = _ => new EngineStepViewport(width, height, scale),
                    },
                    _ => Task.FromResult<object?>(null)
                )(),
        });
        await using var session = await RuntimeAsync(engine);

        await Read<Gadget>(session).Attach();

        Assert.Equal(StepStatus.Passed, session.StepRecords[0].Status);
        Assert.Null(session.StepRecords[0].Viewport);
    }

    [Fact]
    public async Task Partial_Builds_a_custom_locator_within_a_locator_of_the_same_session_and_refuses_one_from_another_session_or_attempt()
    {
        await using var session = await RuntimeAsync(Extended(_ => new object()));
        var selector = WebLocators.SelectorNode("td");
        var row = session.Screen.GetByRole("row");

        Assert.Equal(
            selector with
            {
                Parent = row.Query,
            },
            EngineExtend.CustomLocator(session.Screen, selector, new CustomLocatorOptions { Within = row }).Query
        );
        // A locator of another attempt resolves through another engine session: refused, never bound to that session's engine.
        await using var anotherAttempt = await RuntimeAsync(Extended(_ => new object()));
        var other = anotherAttempt.Screen.GetByRole("row");
        var refused = Assert.Throws<TestException>(() =>
            EngineExtend.CustomLocator(
                session.Screen,
                selector,
                new CustomLocatorOptions { Within = other, Api = "screen.locator({ within })" }
            )
        );
        Assert.Equal("INVALID_LOCATOR", refused.Code);
        Assert.Contains(
            "screen.locator({ within }) requires a locator made by this screen",
            refused.Message,
            StringComparison.Ordinal
        );
        // A locator that e2e did not make (`{}` as a Locator) cannot be written in C#.
    }

    [Fact]
    public async Task Maps_an_EngineError_a_member_step_throws_onto_the_runner_taxonomy_and_leaves_other_errors_as_thrown()
    {
        var engine = Extended(step =>
        {
            Func<Task> Throwing(string name, Func<Exception> error, Func<object?[], string>? label = null) =>
                () => step.Step<object?>(new EngineStepOptions { Name = name, Label = label }, _ => throw error())();
            return new Gadget
            {
                Accessor = () =>
                    new Dictionary<string, Func<Task>>
                    {
                        ["lost"] = Throwing("gadget.lost", () =>
                            new EngineException(
                                "INVALID_STATE",
                                "appstate requires an active session",
                                retryable: false
                            )
                        ),
                        ["slow"] = Throwing("gadget.slow", () =>
                            new EngineException("OPERATION_TIMEOUT", "appstate timed out", retryable: false)
                        ),
                        ["wait"] = Throwing(
                            "gadget.wait",
                            () => new EngineException("OPERATION_TIMEOUT", "wait timed out", retryable: false),
                            _ => "\"foo.css\""
                        ),
                        ["denied"] = Throwing("gadget.denied", () => new TestException("POLICY_DENIED", "no")),
                        ["plain"] = Throwing("gadget.plain", () => new InvalidOperationException("plain failure")),
                    },
            };
        });
        await using var session = await RuntimeAsync(engine);
        var gadget = (Dictionary<string, Func<Task>>)Read<Gadget>(session).Accessor();

        var lost = await Assert.ThrowsAsync<TestException>(gadget["lost"]);
        Assert.Equal(("APP_NOT_OPEN", "appstate requires an active session"), (lost.Code, lost.Message));
        var slow = await Assert.ThrowsAsync<TestException>(gadget["slow"]);
        Assert.Equal(("ACTION_FAILED", "operation timed out in gadget.slow"), (slow.Code, slow.Message));
        var wait = await Assert.ThrowsAsync<TestException>(gadget["wait"]);
        Assert.Equal(("ACTION_FAILED", "operation timed out in gadget.wait \"foo.css\""), (wait.Code, wait.Message));
        Assert.Equal("POLICY_DENIED", (await Assert.ThrowsAsync<TestException>(gadget["denied"])).Code);
        Assert.Equal("plain failure", (await Assert.ThrowsAsync<InvalidOperationException>(gadget["plain"])).Message);
    }

    [Fact]
    public async Task Takes_a_timeout_functions_named_budget_so_a_matcher_falls_back_to_the_assertion_timeout_when_the_call_names_none()
    {
        var budgets = new List<TimeSpan>();
        var engine = Extended(step =>
        {
            var expect = step.Step<TimeSpan?, object?>(
                new EngineStepOptions
                {
                    Name = "gadget.expect",
                    Assertion = true,
                    Timeout = args =>
                        args[0] is TimeSpan given ? EngineStepBudget.Of(given) : EngineStepBudget.Assertion,
                },
                (call, _) =>
                {
                    budgets.Add(call.Timeout);
                    return Task.FromResult<object?>(null);
                }
            );
            return new Gadget { Attach = () => expect(null), Fail = () => expect(TimeSpan.FromMilliseconds(500)) };
        });
        await using var session = await RuntimeAsync(
            engine,
            actionTimeout: TimeSpan.FromSeconds(2),
            assertionTimeout: TimeSpan.FromSeconds(3)
        );
        var gadget = Read<Gadget>(session);

        await gadget.Attach();
        await gadget.Fail();

        // A call's budget is read off a deadline a moment after it was set: a few milliseconds under the timeout it names.
        Assert.InRange(budgets[0], TimeSpan.FromMilliseconds(2900), TimeSpan.FromSeconds(3));
        Assert.InRange(budgets[1], TimeSpan.FromMilliseconds(400), TimeSpan.FromMilliseconds(500));
    }

    [Fact]
    public async Task Refuses_a_step_named_other_than_as_a_dotted_lower_camel_API()
    {
        await using var session = await RuntimeAsync(
            Extended(step =>
            {
                _ = step.Step<object?>(new EngineStepOptions { Name = "Gadget Bad" }, _ =>
                    Task.FromResult<object?>(null)
                );
                return new Gadget();
            })
        );

        var refused = Assert.Throws<ConfigurationException>(() => session.Context.Context!.Members<Gadget>());

        Assert.Equal("INVALID_CONFIG", refused.Code);
        Assert.Contains("dotted lower-camel", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Runs_a_custom_locator_through_the_scope_of_a_scoped_screen()
    {
        var screen = ScreenFixture.Create();
        var scoped = EngineExtend.ScopeScreen(screen, expression => WebLocators.FrameNode("#pay", expression));

        Assert.Equal(
            WebLocators.FrameNode("#pay", WebLocators.SelectorNode("td")),
            EngineExtend.CustomLocator(scoped, WebLocators.SelectorNode("td")).Query
        );
        // A scope of a scope wraps the outer one around the inner.
        var nested = EngineExtend.ScopeScreen(scoped, expression => WebLocators.FrameNode("#card", expression));
        Assert.Equal(
            WebLocators.FrameNode("#pay", WebLocators.FrameNode("#card", screen.GetByRole("button").Query)),
            nested.GetByRole("button").Query
        );
    }

    [Fact]
    public void Refuses_an_extension_whose_alias_is_not_a_deprecated_fixture()
    {
        var good = new EngineExtension { Aliases = new Dictionary<string, object> { ["browser"] = new object() } };
        Assert.Same(good, EngineResults.CheckExtension(good, "fake"));

        var unknown = Assert.Throws<EngineException>(() =>
            EngineResults.CheckExtension(
                new EngineExtension { Aliases = new Dictionary<string, object> { ["gadget"] = new object() } },
                "fake"
            )
        );
        Assert.Equal("ENGINE_FAILURE", unknown.Code);
        Assert.Contains("aliases.gadget is not a deprecated fixture", unknown.Message, StringComparison.Ordinal);
        Assert.Equal(
            "ENGINE_FAILURE",
            Assert.Throws<EngineException>(() => EngineResults.CheckExtension(null, "fake")).Code
        );
    }

    private sealed class Size
    {
        public int Width { get; set; }

        public int Height { get; set; }

        public double Scale { get; set; }
    }
}

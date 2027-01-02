// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using E2E.Engine;

namespace E2E.Tests.SdkTypes;

/// <summary>
/// Upstream's <c>tests/types/sdk-types.ts</c>, the lines the <c>grammar-tools-export</c> commit adds (e2e-inc/e2e#960), the
/// <c>onBeforeAction</c> commit adds (e2e-inc/e2e#1387), and the request-header-value commit adds (e2e-inc/e2e#3308). Upstream checks
/// them with the type checker; here they are reflection checks of the public API. Not ported: the lines upstream's checks keep for the
/// AI SDK's <c>ToolSet</c>, which the port has no counterpart of (<see cref="ToolLoopTool"/> stands in for it).
/// </summary>
public sealed class SdkTypesTests
{
    private static readonly Assembly Library = typeof(AgentTools).Assembly;

    // "A custom loop keeps the built-in actions: the grammar tools take the loop's guard, and their rules are text."
    [Fact]
    public void Partial_a_custom_loop_keeps_the_built_in_actions()
    {
        var create = typeof(AgentTools).GetMethod(
            nameof(AgentTools.CreateGrammarTools),
            BindingFlags.Public | BindingFlags.Static
        )!;
        Assert.Equal(typeof(IReadOnlyList<ToolLoopTool>), create.ReturnType);
        Assert.Equal(
            [typeof(StepExecutorContext), typeof(GrammarToolsOptions)],
            create.GetParameters().Select(parameter => parameter.ParameterType)
        );
        Assert.Equal(
            typeof(Func<Func<Task<string>>, Task<string>>),
            typeof(GrammarToolsOptions).GetProperty(nameof(GrammarToolsOptions.Guard))!.PropertyType
        );
        Assert.Equal(typeof(string), typeof(DefaultAgent).GetField(nameof(DefaultAgent.BaseRules))!.FieldType);
        Assert.False(string.IsNullOrWhiteSpace(DefaultAgent.BaseRules));
    }

    // "await agent.assert('all settings are reachable', { explore: true, maxSteps: 10, maxModelCalls: 6, vision: 'only' })".
    [Fact]
    public void Accepts_exploration_options_on_an_assertion()
    {
        var options = new AssertOptions
        {
            Explore = true,
            MaxSteps = 10,
            MaxModelCalls = 6,
            Vision = VisionMode.Only,
        };

        Assert.True(options.Explore);
        Assert.Equal((10, 6, VisionMode.Only), (options.MaxSteps, options.MaxModelCalls, options.Vision));
    }

    // "expect(10n).toBeGreaterThan(5n)" and the three lines after it (e2e-inc/e2e#4665). "@ts-expect-error an ordering bound is a
    // number or a bigint" has no check here: a string bound does not compile.
    [Fact]
    public void Takes_a_number_or_a_bigint_as_an_ordering_bound()
    {
        Expect.That(new BigInteger(10)).ToBeGreaterThan(new BigInteger(5));
        Expect.That(10).ToBeGreaterThanOrEqual(new BigInteger(10));
        Expect.That(new BigInteger(1)).ToBeLessThan(new BigInteger(2));
        Expect.That(new BigInteger(1)).Not.ToBeLessThanOrEqual(new BigInteger(0));
    }

    // "@ts-expect-error the screen presenter stays internal" and "failure causes stay internal".
    [Fact]
    public void The_screen_presenter_and_the_failure_causes_stay_internal()
    {
        var options = typeof(GrammarToolsOptions).GetProperties(BindingFlags.Public | BindingFlags.Instance);
        Assert.Equal([nameof(GrammarToolsOptions.Guard)], options.Select(property => property.Name));
        Assert.False(Library.GetType("E2E.ScreenPresenter")!.IsPublic);
        Assert.False(Library.GetType("E2E.ScreenUpdateOptions")!.IsPublic);
        Assert.DoesNotContain(typeof(AgentTools).GetMethods(BindingFlags.Public | BindingFlags.Static), method =>
            method.Name == "GrammarTools"
        );
    }

    // "An executor outside the AI SDK loop keeps the built-in verdict: the tool, its rules as text, and the verdict it collected."
    [Fact]
    public void Partial_an_executor_outside_the_loop_keeps_the_built_in_verdict()
    {
        var conclusion = AgentTools.CreateVerdictTool();
        Assert.IsType<ModelTool>(conclusion.Tool);
        Assert.Equal(
            typeof(StepVerdict),
            Nullable.GetUnderlyingType(typeof(VerdictTool).GetProperty(nameof(VerdictTool.Verdict))!.PropertyType)
                ?? typeof(VerdictTool).GetProperty(nameof(VerdictTool.Verdict))!.PropertyType
        );
        Assert.Null(conclusion.Verdict);
        Assert.False(string.IsNullOrWhiteSpace(AgentTools.VerdictRules));
        Assert.Equal(typeof(string), typeof(AgentTools).GetField(nameof(AgentTools.VerdictRules))!.FieldType);
    }

    // "const recorder = createVerdictTool('act', { checks: executorContext.recordChecks ?? false });
    // recorder.verdict()?.verify satisfies readonly ReplayCheck[] | undefined; executorContext.verifyOnly satisfies boolean | undefined."
    [Fact]
    public void Partial_a_verdict_tool_offers_replay_checks_and_an_executor_knows_when_it_only_verifies()
    {
        Assert.True(typeof(VerdictToolOptions).IsPublic);
        Assert.Equal(
            typeof(bool),
            typeof(VerdictToolOptions).GetProperty(nameof(VerdictToolOptions.Checks))!.PropertyType
        );
        Assert.Equal(
            typeof(RecordChecksDelegate),
            typeof(VerdictToolOptions).GetProperty(nameof(VerdictToolOptions.RecordChecks))!.PropertyType
        );
        var recorder = AgentTools.CreateVerdictTool(ExecutorStepKind.Act, new VerdictToolOptions { Checks = true });
        Assert.IsType<ModelTool>(recorder.Tool);
        Assert.Equal(
            typeof(IReadOnlyList<ReplayCheck>),
            typeof(StepVerdict).GetProperty(nameof(StepVerdict.Verify))!.PropertyType
        );
        Assert.Equal(
            typeof(bool),
            typeof(StepExecutorContext).GetProperty(nameof(StepExecutorContext.VerifyOnly))!.PropertyType
        );
    }

    // "A runtime hard stop narrows to the AgentError the step rethrows untouched."
    [Fact]
    public void Partial_a_runtime_hard_stop_is_told_apart_from_a_failure()
    {
        Assert.True(StepExecutors.IsRuntimeHardStop(new AgentException("STEP_TIMEOUT", "timed out")));
        Assert.False(StepExecutors.IsRuntimeHardStop(new AgentException("ACTION_FAILED", "failed")));
    }

    // "A grammar tool's result is a rendered screen: text, or text with its screenshot." The port's result is ToolLoopResult.
    [Fact]
    public void Partial_a_grammar_tool_answers_text_or_text_with_its_screenshot()
    {
        Assert.True(typeof(ToolLoopResult).IsPublic);
        Assert.Equal(typeof(string), typeof(ToolLoopResult).GetProperty(nameof(ToolLoopResult.Content))!.PropertyType);
        var pixels = typeof(ToolLoopResult).GetProperty(nameof(ToolLoopResult.Pixels))!.PropertyType;
        Assert.Equal(typeof(ExecutorPixels), Nullable.GetUnderlyingType(pixels) ?? pixels);
        Assert.Equal(
            typeof(string),
            typeof(ExecutorPixels).GetProperty(nameof(ExecutorPixels.MediaType))!.PropertyType
        );
    }

    // The lines the onBeforeAction commit adds (e2e-inc/e2e#1387): the event holds an index and a source and nothing a dispatch has not
    // committed ("before dispatch has no committed summary", "no engine target or geometry is exposed"), the hook is a function, and an
    // assertion has no before-action observer. Upstream's `onBeforeAction: true` check has no counterpart: a delegate cannot be anything else.
    [Fact]
    public void Partial_the_before_action_observer_sees_an_index_and_a_source_and_acts_take_it_but_assertions_do_not()
    {
        Assert.Equal(
            [nameof(BeforeActionEvent.Index), nameof(BeforeActionEvent.Source)],
            typeof(BeforeActionEvent)
                .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Select(property => property.Name)
                .Order(StringComparer.Ordinal)
        );
        Assert.Equal(typeof(int), typeof(BeforeActionEvent).GetProperty(nameof(BeforeActionEvent.Index))!.PropertyType);
        Assert.Equal(
            typeof(ActionSource),
            typeof(BeforeActionEvent).GetProperty(nameof(BeforeActionEvent.Source))!.PropertyType
        );
        Assert.True(typeof(Delegate).IsAssignableFrom(typeof(BeforeActionHook)));
        Assert.Equal(
            typeof(BeforeActionHook),
            typeof(ActOptions).GetProperty(nameof(ActOptions.OnBeforeAction))!.PropertyType
        );
        Assert.Null(typeof(AssertOptions).GetProperty("OnBeforeAction"));
    }

    // Upstream e2e-inc/e2e#3007 removes the computed-style reads: a project tool observes, an executor observes, and neither has
    // a style reader; `readStyle` is not a member of the engine handle, and the read options and result types are gone.
    [Fact]
    public void A_tool_and_an_executor_have_no_computed_style_reader()
    {
        Assert.NotNull(
            typeof(AgentToolContext).GetMethod(
                nameof(AgentToolContext.ObserveAsync),
                BindingFlags.Public | BindingFlags.Instance
            )
        );
        Assert.Null(typeof(AgentToolContext).GetMethod("ReadAsync", BindingFlags.Public | BindingFlags.Instance));
        Assert.Null(typeof(StepExecutorContext).GetMethod("ReadAsync", BindingFlags.Public | BindingFlags.Instance));
        Assert.Null(typeof(EngineSessionHandle).GetProperty("ReadStyle"));
        Assert.Null(typeof(AgentToolContext).Assembly.GetType("E2E.ExecutorReadOptions"));
        Assert.Null(typeof(AgentToolContext).Assembly.GetType("E2E.ExecutorReadResult"));
    }

    // The lines the toBeEditable commit adds (e2e-inc/e2e#1962): "toBeEditable takes Playwright's editable flag and a timeout" (also
    // negated, returning Promise<void>), "@ts-expect-error the flag is a boolean" and "@ts-expect-error toBeEditable has no enabled flag".
    // Upstream checks them with the type checker; here they are reflection checks of the public API.
    [Fact]
    public void Partial_toBeEditable_takes_the_editable_flag_and_a_timeout_and_no_enabled_flag()
    {
        foreach (var type in new[] { typeof(LocatorExpect), typeof(SoftLocatorExpect) })
        {
            var method = Assert.Single(type.GetMethods(), method => method.Name == "ToBeEditableAsync");
            Assert.Equal(typeof(Task), method.ReturnType);
            Assert.Equal(
                [typeof(bool), typeof(TimeSpan?), typeof(CancellationToken)],
                method.GetParameters().Select(parameter => parameter.ParameterType)
            );
            Assert.Equal(
                ["editable", "timeout", "cancellationToken"],
                method.GetParameters().Select(parameter => parameter.Name)
            );
        }

        Assert.NotNull(typeof(LocatorExpect).GetProperty(nameof(LocatorExpect.Not)));
    }

    // The lines the blur commit adds (e2e-inc/e2e#1919): "void (blurTarget.blur satisfies (options?: ActionOptions) => Promise<void>)",
    // "@ts-expect-error blur accepts action options, not a selector", and a LocatorActionKind outside KNOWN_LOCATOR_ACTION_KINDS is a
    // compile error. Upstream checks them with the type checker; here they are reflection checks of the public API.
    [Fact]
    public void Partial_blur_takes_action_options_and_every_locator_action_kind_is_known()
    {
        var blur = Assert.Single(typeof(Locator).GetMethods(), method => method.Name == nameof(Locator.BlurAsync));
        Assert.Equal(typeof(Task), blur.ReturnType);
        Assert.Equal(
            [typeof(ActionOptions), typeof(CancellationToken)],
            blur.GetParameters().Select(parameter => parameter.ParameterType)
        );

        var kinds = typeof(LocatorAction)
            .GetNestedTypes(BindingFlags.Public)
            .Where(type => !type.IsAbstract && type.IsSubclassOf(typeof(LocatorAction)))
            .Select(type => EngineActionKinds.Of((LocatorAction)RuntimeHelpers.GetUninitializedObject(type)))
            .ToList();
        Assert.NotEmpty(kinds);
        Assert.Empty(kinds.Except(EngineActionKinds.KnownLocator));
    }

    // The lines the request-header-value commit adds (e2e-inc/e2e#3308), in upstream's "request" test: header values take a
    // string, number, boolean, or bigint in objects and entries ("{ 'x-n': 1, flag: false, count: 2n }", "[['x-n', 1], ['flag', false]]"),
    // optional headers and HeadersInit are accepted, and the three "@ts-expect-error" lines reject null and undefined in
    // objects and tuple entries. Upstream checks them with the type checker; here they are reflection checks of the public
    // API. Not portable: `undefined` is `default(RequestHeaderValue)` in C#, which a struct cannot refuse at compile time,
    // and `HeadersInit` has no C# counterpart (the port takes entries only).
    [Fact]
    public void Partial_request_header_values_reject_null_and_undefined()
    {
        var headersType = typeof(APIRequestOptions).GetProperty(nameof(APIRequestOptions.Headers))!.PropertyType;
        Assert.Equal(typeof(IEnumerable<KeyValuePair<string, RequestHeaderValue>>), headersType);
        var pair = headersType.GetGenericArguments()[0];
        Assert.Equal(typeof(KeyValuePair<string, RequestHeaderValue>), pair);
        var value = pair.GetGenericArguments()[1];
        Assert.Equal(typeof(RequestHeaderValue), value);
        Assert.True(value.IsValueType);
        Assert.Null(Nullable.GetUnderlyingType(value));

        var conversions = typeof(RequestHeaderValue)
            .GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Where(method => method.Name == "op_Implicit")
            .Select(method => method.GetParameters()[0].ParameterType)
            .OrderBy(type => type.Name, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(
            new[] { typeof(bool), typeof(int), typeof(long), typeof(string) }
                .OrderBy(type => type.Name, StringComparer.Ordinal)
                .ToArray(),
            conversions
        );

        var accepted = new Dictionary<string, RequestHeaderValue>
        {
            ["x-n"] = 1,
            ["flag"] = false,
            ["count"] = 2L,
            ["authorization"] = "Bearer t",
        };
        var optional = new Dictionary<string, RequestHeaderValue>();
        var entries = new List<KeyValuePair<string, RequestHeaderValue>> { new("x-n", 1), new("flag", false) };
        Assert.Same(accepted, new APIRequestOptions { Headers = accepted }.Headers);
        Assert.Same(optional, new APIRequestOptions { Headers = optional }.Headers);
        Assert.Same(entries, new APIRequestFetchOptions { Headers = entries }.Headers);
    }

    // The Fetch Response lines of the request commit (e2e-inc/e2e#3404) in upstream's "request" test, as reflection checks of the public
    // API instead of the type checker. Not portable: C# has no `@ts-expect-error`, so the two refused calls (`body()` as a method and
    // `json<T>()`) are not checked, and `blob()` has no counterpart (hardkoded/e2e-dotnet#4141 tracks it and multipart `formData()`).
    [Fact]
    public void Partial_request_returns_a_Fetch_Response()
    {
        foreach (
            var name in new[]
            {
                "FetchAsync",
                "GetAsync",
                "PostAsync",
                "PutAsync",
                "PatchAsync",
                "DeleteAsync",
                "HeadAsync",
            }
        )
        {
            Assert.Equal(typeof(Task<Response>), typeof(APIRequest).GetMethod(name)!.ReturnType);
        }

        Assert.Equal(typeof(int), typeof(Response).GetProperty(nameof(Response.Status))!.PropertyType);
        Assert.Equal(typeof(bool), typeof(Response).GetProperty(nameof(Response.Ok))!.PropertyType);
        Assert.Equal(typeof(string), typeof(Response).GetProperty(nameof(Response.StatusText))!.PropertyType);
        Assert.Equal(typeof(Headers), typeof(Response).GetProperty(nameof(Response.Headers))!.PropertyType);
        Assert.Equal(typeof(Stream), typeof(Response).GetProperty(nameof(Response.Body))!.PropertyType);
        Assert.Equal(typeof(bool), typeof(Response).GetProperty(nameof(Response.BodyUsed))!.PropertyType);
        Assert.Equal(typeof(bool), typeof(Response).GetProperty(nameof(Response.Redirected))!.PropertyType);
        Assert.Equal(typeof(string), typeof(Response).GetProperty(nameof(Response.Type))!.PropertyType);
        Assert.Equal(typeof(Response), typeof(Response).GetMethod(nameof(Response.Clone))!.ReturnType);
        Assert.Equal(typeof(Task<byte[]>), typeof(Response).GetMethod(nameof(Response.BytesAsync))!.ReturnType);
        Assert.Equal(
            typeof(IReadOnlyList<string>),
            typeof(Headers).GetMethod(nameof(Headers.GetSetCookie))!.ReturnType
        );
        Assert.Equal(typeof(string), typeof(Headers).GetMethod(nameof(Headers.Get))!.ReturnType);
        // A browser response keeps its own readers, and now has `Ok` and `StatusText` for certain.
        Assert.Equal(typeof(bool), typeof(WebResponse).GetProperty(nameof(WebResponse.Ok))!.PropertyType);
        Assert.Equal(typeof(string), typeof(WebResponse).GetProperty(nameof(WebResponse.StatusText))!.PropertyType);
        Assert.Equal(typeof(Task<byte[]>), typeof(WebResponse).GetMethod(nameof(WebResponse.BodyAsync))!.ReturnType);
    }

    // The streamed uploads and Fetch options lines of the request commit (e2e-inc/e2e#3415) in upstream's "request" test. Upstream checks
    // them with the type checker; here they are reflection checks of the public API. Not portable: C# has no async iterable body (the
    // port streams a StreamContent), no duplex option (a stream needs none), and no credentials or mode options to reject at compile time.
    [Fact]
    public void Partial_request_accepts_streamed_bodies_and_fetch_options()
    {
        Assert.True(typeof(StreamContent).IsSubclassOf(typeof(HttpContent)));
        var options = typeof(APIRequestOptions)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Select(property => property.Name)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(
            new[]
            {
                nameof(APIRequestOptions.Body),
                nameof(APIRequestOptions.Cache),
                nameof(APIRequestOptions.Headers),
                nameof(APIRequestOptions.Integrity),
                nameof(APIRequestOptions.Json),
                nameof(APIRequestOptions.KeepAlive),
                nameof(APIRequestOptions.Params),
                nameof(APIRequestOptions.Priority),
                nameof(APIRequestOptions.Query),
                nameof(APIRequestOptions.Redirect),
                nameof(APIRequestOptions.Referrer),
                nameof(APIRequestOptions.ReferrerPolicy),
                nameof(APIRequestOptions.Timeout),
            }
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToArray(),
            options
        );
        Assert.Equal(
            typeof(string),
            typeof(APIRequestOptions).GetProperty(nameof(APIRequestOptions.Referrer))!.PropertyType
        );
        Assert.Equal(
            typeof(RequestReferrerPolicy),
            typeof(APIRequestOptions).GetProperty(nameof(APIRequestOptions.ReferrerPolicy))!.PropertyType
        );
        Assert.Equal(
            typeof(RequestCache),
            typeof(APIRequestOptions).GetProperty(nameof(APIRequestOptions.Cache))!.PropertyType
        );
        Assert.Equal(
            typeof(string),
            typeof(APIRequestOptions).GetProperty(nameof(APIRequestOptions.Integrity))!.PropertyType
        );
        Assert.Equal(
            typeof(bool),
            typeof(APIRequestOptions).GetProperty(nameof(APIRequestOptions.KeepAlive))!.PropertyType
        );
        Assert.Equal(
            typeof(RequestPriority),
            typeof(APIRequestOptions).GetProperty(nameof(APIRequestOptions.Priority))!.PropertyType
        );
        Assert.Equal(
            typeof(string),
            typeof(APIRequestFetchOptions).GetProperty(nameof(APIRequestFetchOptions.Method))!.PropertyType
        );

        var created = new APIRequestOptions
        {
            Body = new StreamContent(new MemoryStream()),
            Referrer = "https://example.com/",
            ReferrerPolicy = RequestReferrerPolicy.Origin,
            Cache = RequestCache.NoStore,
            Integrity = "sha256-AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=",
            KeepAlive = true,
            Priority = RequestPriority.High,
        };
        Assert.IsType<StreamContent>(created.Body);
        Assert.Equal(RequestReferrerPolicy.Origin, created.ReferrerPolicy);
        Assert.Equal(RequestCache.NoStore, created.Cache);
        Assert.Equal(RequestPriority.High, created.Priority);
        Assert.True(created.KeepAlive);
        var fetched = new APIRequestFetchOptions { Method = "pAtCh", Cache = RequestCache.NoStore };
        Assert.Equal("pAtCh", fetched.Method);
        Assert.Equal(RequestCache.OnlyIfCached, RequestCache.OnlyIfCached);
    }
}

// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.Helpers;

namespace E2E.Tests.Engine;

/// <summary>
/// Upstream's <c>describe('defineEngine')</c> (<c>engine.test.ts</c>). The first three are upstream's cases over <see cref="Engine{TWorkerData}"/>.
/// The rest are the cases upstream had for the manifest, over the port's <see cref="EngineManifest.DefineEngine"/> and <see cref="EngineSpec"/>;
/// they go when those do (#3735). Upstream checks an object literal's keys and a value's JavaScript type at runtime; a C# record has the fields it
/// has, so those cases are skipped (listed in the PR) or partial (the part that a typed record can still express is checked).
/// </summary>
public sealed class DefineEngineTests
{
    private static EngineSpec Toy() =>
        new()
        {
            AppIdentity = (_, _) => "test-app",
            Name = "toy",
            Version = "1.0.0",
            Platform = "toy",
            Observe = (_, _) =>
                Task.FromResult(Snapshot.Of([Snapshot.Node("n1", "Save"), Snapshot.Node("n2", "Cancel")])),
        };

    private static EngineSpec Bare() =>
        new()
        {
            AppIdentity = (_, _) => "test-app",
            Name = "toy",
            Version = "1",
            Platform = "toy",
        };

    // Partial: there is no defineEngine to return its argument (a C# definition is the record itself), and upstream's start: 'yes' does not compile.
    [Fact]
    public void Partial_Returns_the_engine_unchanged_and_isEngine_checks_its_structural_shape()
    {
        var engine = BareEngine();
        Assert.True(EngineResults.IsEngine(engine));
        Assert.False(EngineResults.IsEngine(null));
        Assert.False(EngineResults.IsEngine("web"));
        Assert.False(EngineResults.IsEngine(new Func<Engine<object>>(() => engine)));
        Assert.False(EngineResults.IsEngine(new { Name = "toy", Version = "1.0.0" }));
        Assert.False(EngineResults.IsEngine(engine with { Version = "" }));
    }

    [Fact]
    public async Task Opens_handles_that_declare_only_dispose_when_the_engine_has_no_start_hook_offering_no_verbs()
    {
        var engine = new Engine<object>
        {
            Name = "empty",
            Version = "1.0.0",
            Platform = "none",
            AppIdentity = (_, _) => "empty",
        };
        var session = await OpenAsync(engine);

        var refused = await Assert.ThrowsAsync<ConfigurationException>(() => session.ObserveAsync(Snapshot.Operation));
        Assert.Contains("no engine capability for observation", refused.Message, StringComparison.Ordinal);
        Assert.Empty(session.Verbs);
    }

    // The engine and its handle are records here, so a class hands them its instance methods; each keeps its instance.
    [Fact]
    public async Task Accepts_class_instances_for_the_engine_and_its_handles_prototype_methods_keep_their_this()
    {
        var body = new ToyHandleBody();
        var toy = new ClassToy(body);
        var engine = new Engine<object>
        {
            Name = "class-toy",
            Version = "2.0.0",
            Platform = "toy",
            AppIdentity = toy.AppIdentity,
            Start = toy.StartAsync,
        };
        var session = await OpenAsync(engine);
        Assert.Equal(1, toy.Started);
        Assert.Equal(["tap"], session.Actions);
        await session.ObserveAsync(Snapshot.Operation);
        await session.PerformAsync(new NodeRef("n1", "b1"), new LocatorAction.Tap(), Snapshot.Operation);
        await session.App.OpenAsync("https://example.test/", Snapshot.Operation);
        Assert.Equal(111, body.Observed);
    }

    /// <summary>Upstream's <c>openEngineSession</c> helper: a worker started as the engine says, one handle opened on it, and a session over it.</summary>
    private static async Task<ITargetSession> OpenAsync(Engine<object> engine)
    {
        var worker = await EngineManifest.StartAsync(
            engine,
            new EngineStartOptions<object> { Signal = CancellationToken.None, OnEvent = _ => { } }
        );
        var handle = await EngineSessionFactory.OpenHandleAsync(
            worker,
            engine.Name,
            new EngineOpenOptions { Signal = CancellationToken.None }
        );
        return EngineSessionFactory.CreateEngineSession(
            new EngineSessionOptions
            {
                Engine = handle,
                EngineName = engine.Name,
                TargetName = "fake",
            }
        );
    }

    private static Engine<object> BareEngine() =>
        new()
        {
            Name = "toy",
            Version = "1.0.0",
            Platform = "toy",
            AppIdentity = (_, _) => "toy",
        };

    private sealed class ToyHandleBody
    {
        public int Observed { get; private set; }

        public Task<EngineSnapshot> ObserveAsync(ObserveOptions? options, EngineCall call)
        {
            Observed += 1;
            return Task.FromResult(Snapshot.Of([]));
        }

        public Task PerformAsync(NodeRef reference, LocatorAction action, EngineCall call)
        {
            Observed += 10;
            return Task.CompletedTask;
        }

        public Task NavigateAsync(EngineNavigateOptions options, EngineCall call)
        {
            Observed += 100;
            return Task.CompletedTask;
        }

        public Task DisposeAsync(EngineDisposeOptions options) => Task.CompletedTask;
    }

    private sealed class ClassToy(ToyHandleBody body)
    {
        private const string Name = "class-toy";

        public int Started { get; private set; }

        public string AppIdentity(EngineAppDeclaration app, string projectRoot) => Name;

        public Task<EngineWorker> StartAsync(EngineStartOptions<object> options)
        {
            Started += 1;
            return Task.FromResult(
                new EngineWorker
                {
                    Open = _ =>
                        Task.FromResult(
                            new EngineSessionHandle
                            {
                                Actions = new EngineActions { Kinds = ["tap"] },
                                Observe = body.ObserveAsync,
                                Perform = body.PerformAsync,
                                Navigate = body.NavigateAsync,
                                Dispose = body.DisposeAsync,
                            }
                        ),
                    Dispose = _ => Task.CompletedTask,
                }
            );
        }
    }

    [Fact]
    public void Computes_the_capability_set_from_declared_members_perform_is_the_actions_capability()
    {
        var handle = EngineManifest.DefineEngine(
            Toy() with
            {
                Actions = ["tap", "fill"],
                Perform = (_, _, _) => Task.CompletedTask,
            }
        );

        Assert.Equal(["actions", "observation"], handle.Capabilities.Order(StringComparer.Ordinal));
        Assert.Equal(["tap", "fill"], handle.Actions);
        Assert.True(EngineManifest.IsEngineHandle(handle));
    }

    /// <summary>
    /// Partial: upstream also asserts the handle's arrays are frozen. A C# list cannot be frozen; the handle keeps its own copy of the kind list,
    /// which this checks by changing the declared list after the definition.
    /// </summary>
    [Fact]
    public void Partial_Computes_the_capability_set_from_declared_members_and_keeps_its_own_copy_of_the_action_list()
    {
        var declared = new List<string> { "tap", "fill" };
        var handle = EngineManifest.DefineEngine(
            Toy() with
            {
                Actions = declared,
                Perform = (_, _, _) => Task.CompletedTask,
            }
        );

        declared.Add("press");

        Assert.Equal(["tap", "fill"], handle.Actions);
    }

    [Fact]
    public void Rejects_perform_locate_and_performAt_without_observe_their_refs_are_observation_refs()
    {
        var perform = Assert.Throws<ConfigurationException>(() =>
            EngineManifest.DefineEngine(
                Bare() with
                {
                    Actions = EngineActionKinds.Locator,
                    Perform = (_, _, _) => Task.CompletedTask,
                }
            )
        );
        Assert.Contains("perform without observe", perform.Message, StringComparison.Ordinal);

        var locate = Assert.Throws<ConfigurationException>(() =>
            EngineManifest.DefineEngine(
                Bare() with
                {
                    Locate = (_, _) => Task.FromResult<IReadOnlyList<SemanticNode>>([]),
                }
            )
        );
        Assert.Contains("locate without observe", locate.Message, StringComparison.Ordinal);

        var performAt = Assert.Throws<ConfigurationException>(() =>
            EngineManifest.DefineEngine(
                Bare() with
                {
                    PointerActions = ["tap"],
                    PerformAt = (_, _, _) => Task.CompletedTask,
                }
            )
        );
        Assert.Contains("performAt without observe", performAt.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Rejects_viewportIntersection_without_locate_it_measures_located_nodes()
    {
        Func<NodeRef, OperationContext, Task<E2E.Engine.ViewportIntersection>> viewportIntersection = (_, _) =>
            Task.FromResult(new E2E.Engine.ViewportIntersection(true));

        Assert.Contains(
            "viewportIntersection without locate",
            Assert
                .Throws<ConfigurationException>(() =>
                    EngineManifest.DefineEngine(Toy() with { ViewportIntersection = viewportIntersection })
                )
                .Message,
            StringComparison.Ordinal
        );

        var handle = EngineManifest.DefineEngine(
            Toy() with
            {
                Locate = (_, _) => Task.FromResult<IReadOnlyList<SemanticNode>>([]),
                ViewportIntersection = viewportIntersection,
            }
        );
        Assert.Contains("viewport-intersection", handle.Capabilities);
    }

    [Fact]
    public void Requires_the_action_list_with_perform_and_perform_with_the_action_list()
    {
        var withoutActions = Assert.Throws<ConfigurationException>(() =>
            EngineManifest.DefineEngine(Toy() with { Perform = (_, _, _) => Task.CompletedTask })
        );
        Assert.Contains(
            "perform without actions: list the action kinds",
            withoutActions.Message,
            StringComparison.Ordinal
        );

        var withoutPerform = Assert.Throws<ConfigurationException>(() =>
            EngineManifest.DefineEngine(Toy() with { Actions = ["tap"] })
        );
        Assert.Contains("actions without perform", withoutPerform.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Partial: upstream also refuses a non-boolean <c>tapModifiers</c>, which a C# <c>bool?</c> cannot hold; the other rules are checked.
    /// </summary>
    [Fact]
    public void Partial_Carries_tapModifiers_onto_the_handle_only_with_perform()
    {
        Assert.True(
            EngineManifest
                .DefineEngine(
                    Toy() with
                    {
                        Actions = ["tap"],
                        Perform = (_, _, _) => Task.CompletedTask,
                        TapModifiers = true,
                    }
                )
                .TapModifiers
        );
        Assert.Null(
            EngineManifest
                .DefineEngine(
                    Toy() with
                    {
                        Actions = ["tap"],
                        Perform = (_, _, _) => Task.CompletedTask,
                        TapModifiers = false,
                    }
                )
                .TapModifiers
        );

        var error = Assert.Throws<ConfigurationException>(() =>
            EngineManifest.DefineEngine(Toy() with { TapModifiers = true })
        );
        Assert.Contains("tapModifiers without perform", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Keeps_the_SPI_v1_list_stable_and_accepts_an_explicitly_declared_upload_action()
    {
        // Not portable, because the C# types refuse them at compile time: "reports malformed action lists as INVALID_CONFIG" for {}, 42, and a string.
        var legacy = EngineManifest.DefineEngine(
            Toy() with
            {
                Actions = EngineActionKinds.Locator,
                Perform = (_, _, _) => Task.CompletedTask,
            }
        );
        Assert.DoesNotContain("setInputFilePayloads", legacy.Actions ?? []);

        var enabled = EngineManifest.DefineEngine(
            Toy() with
            {
                Actions = ["setInputFilePayloads"],
                Perform = (_, _, _) => Task.CompletedTask,
            }
        );
        Assert.Equal(["setInputFilePayloads"], enabled.Actions);
    }

    /// <summary>
    /// Partial: upstream also reports <c>{}</c>, <c>42</c>, and a string as <c>INVALID_CONFIG</c>, which the typed list cannot hold; the
    /// null list is checked.
    /// </summary>
    [Fact]
    public void Partial_Reports_malformed_action_lists_as_INVALID_CONFIG()
    {
        var error = Assert.Throws<ConfigurationException>(() =>
            EngineManifest.DefineEngine(Toy() with { Actions = null, Perform = (_, _, _) => Task.CompletedTask })
        );

        Assert.Equal("INVALID_CONFIG", error.Code);
    }

    /// <summary>
    /// Partial: upstream also refuses a string and a number in the list, which a typed <c>IReadOnlyList&lt;string&gt;</c> cannot hold; the
    /// unknown kind, the repeated kind, and the empty list are checked.
    /// </summary>
    [Fact]
    public void Partial_Closes_the_action_list_known_kinds_each_once_at_least_one()
    {
        ConfigurationException Define(IReadOnlyList<string> actions) =>
            Assert.Throws<ConfigurationException>(() =>
                EngineManifest.DefineEngine(Toy() with { Actions = actions, Perform = (_, _, _) => Task.CompletedTask })
            );

        Assert.Contains(
            "actions names unknown kind \"click\"; expected one of tap, doubleTap",
            Define(["tap", "click"]).Message,
            StringComparison.Ordinal
        );
        Assert.Contains("actions lists \"tap\" twice", Define(["tap", "tap"]).Message, StringComparison.Ordinal);
        Assert.Contains("actions must be a non-empty array", Define([]).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Computes_the_pointer_capability_from_performAt_which_needs_its_pointerActions_list()
    {
        var handle = EngineManifest.DefineEngine(
            Toy() with
            {
                PerformAt = (_, _, _) => Task.CompletedTask,
                PointerActions = ["tap", "longPress"],
            }
        );

        Assert.Equal(["observation", "pointer"], handle.Capabilities.Order(StringComparer.Ordinal));
        Assert.Equal(["tap", "longPress"], handle.PointerActions);

        Assert.Contains(
            "performAt without pointerActions",
            Assert
                .Throws<ConfigurationException>(() =>
                    EngineManifest.DefineEngine(Toy() with { PerformAt = (_, _, _) => Task.CompletedTask })
                )
                .Message,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "pointerActions without performAt",
            Assert
                .Throws<ConfigurationException>(() =>
                    EngineManifest.DefineEngine(Toy() with { PointerActions = ["tap"] })
                )
                .Message,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "pointerActions names unknown kind \"fill\"",
            Assert
                .Throws<ConfigurationException>(() =>
                    EngineManifest.DefineEngine(
                        Toy() with
                        {
                            PerformAt = (_, _, _) => Task.CompletedTask,
                            PointerActions = ["fill"],
                        }
                    )
                )
                .Message,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "pointerActions must be a non-empty array",
            Assert
                .Throws<ConfigurationException>(() =>
                    EngineManifest.DefineEngine(
                        Toy() with
                        {
                            PerformAt = (_, _, _) => Task.CompletedTask,
                            PointerActions = [],
                        }
                    )
                )
                .Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public void Computes_the_keyboard_capability_from_the_keyboard_hooks_which_need_observe_and_both_type_and_press()
    {
        var keyboard = new EngineKeyboardSpec
        {
            Type = (_, _, _) => Task.CompletedTask,
            Press = (_, _) => Task.CompletedTask,
        };

        var handle = EngineManifest.DefineEngine(Toy() with { Keyboard = keyboard });

        Assert.Equal(["keyboard", "observation"], handle.Capabilities.Order(StringComparer.Ordinal));
        Assert.Null(handle.Keyboard!.Dismiss);
        Assert.Contains(
            "keyboard without observe",
            Assert
                .Throws<ConfigurationException>(() => EngineManifest.DefineEngine(Bare() with { Keyboard = keyboard }))
                .Message,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "keyboard.press must be a function",
            Assert
                .Throws<ConfigurationException>(() =>
                    EngineManifest.DefineEngine(
                        Toy() with
                        {
                            Keyboard = new EngineKeyboardSpec { Type = keyboard.Type },
                        }
                    )
                )
                .Message,
            StringComparison.Ordinal
        );
    }

    /// <summary>
    /// Partial: upstream also refuses a non-handle in the secrets list and a non-array value, which the typed <c>IReadOnlyList&lt;Secret&gt;</c>
    /// cannot hold, and asserts the list is frozen. The handle keeps each name once, which is checked.
    /// </summary>
    [Fact]
    public void Partial_Keeps_the_secrets_its_options_hold_as_handles_each_name_once()
    {
        var handle = EngineManifest.DefineEngine(
            Toy() with
            {
                Secrets =
                [
                    E2E.Secret.Create("key", "s3cret-one"),
                    E2E.Secret.Create("key", "s3cret-one"),
                    E2E.Secret.Create("other", "s3cret-two"),
                ],
            }
        );

        Assert.Equal(["key", "other"], handle.Secrets!.Select(secret => secret.Name));
    }

    /// <summary>
    /// Partial: upstream refuses a <c>startVideo</c> without <c>stopVideo</c> and a <c>state</c> without <c>restore</c>, both checked here; it
    /// also rejects an unknown key inside a nested manifest, which a typed record has no way to receive, so that part is not ported.
    /// </summary>
    [Fact]
    public void Partial_Rejects_unknown_keys_inside_nested_manifests_the_grammar_is_closed()
    {
        var video = Assert.Throws<ConfigurationException>(() =>
            EngineManifest.DefineEngine(
                Toy() with
                {
                    Artifacts = new EngineArtifactsSpec
                    {
                        Screenshot = (_, _) => Task.FromResult(Blob.FromBytes([1], "image/png")),
                        StartVideo = _ => Task.CompletedTask,
                    },
                }
            )
        );
        Assert.Contains(
            "artifacts.startVideo and stopVideo must be declared together",
            video.Message,
            StringComparison.Ordinal
        );

        var restore = Assert.Throws<ConfigurationException>(() =>
            EngineManifest.DefineEngine(
                Toy() with
                {
                    State = new EngineStateSpec
                    {
                        Capture = _ => Task.FromResult(new EngineStorageData(Blob.FromBytes([]))),
                    },
                }
            )
        );
        Assert.Contains("state.restore must be a function", restore.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Refuses_a_fixture_named_like_a_method_of_an_e2e_dev_core_session()
    {
        foreach (var fixture in new[] { "close", "saveState", "setDefaultTimeout" })
        {
            var refused = Assert.Throws<ConfigurationException>(() =>
                EngineManifest.DefineEngine(
                    Toy() with
                    {
                        Fixtures = new Dictionary<string, Delegate>
                        {
                            [fixture] = new Func<object>(() => new object()),
                        },
                    }
                )
            );
            Assert.Equal("INVALID_CONFIG", refused.Code);
            Assert.Contains("is a method of every @e2e-dev/core session", refused.Message, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// Partial: upstream also refuses a screens member that is no function by type, an unknown key, and a value that is no object, which the typed
    /// <see cref="EngineScreensSpec"/> cannot spell; a hook left out is checked.
    /// </summary>
    [Fact]
    public void Partial_Requires_list_activate_and_close_of_screens_and_observe_beside_them()
    {
        var screens = new EngineScreensSpec
        {
            List = _ => Task.FromResult<IReadOnlyList<EngineScreen>>([]),
            Activate = (_, _) => Task.CompletedTask,
            Close = (_, _) => Task.CompletedTask,
        };

        var handle = EngineManifest.DefineEngine(Toy() with { Screens = screens });
        Assert.Contains("screens", handle.Capabilities);
        Assert.NotNull(handle.Screens!.List);
        Assert.Null(handle.Screens.Open);
        var opening = EngineManifest.DefineEngine(
            Toy() with
            {
                Screens = screens with { Open = _ => Task.FromResult(new EngineScreen("s2", "", false, false)) },
            }
        );
        Assert.NotNull(opening.Screens!.Open);
        Assert.DoesNotContain("screens", EngineManifest.DefineEngine(Toy()).Capabilities);

        foreach (
            var (member, declared) in new (string, EngineScreensSpec)[]
            {
                ("list", screens with { List = null }),
                ("activate", screens with { Activate = null }),
                ("close", screens with { Close = null }),
            }
        )
        {
            var refused = Assert.Throws<ConfigurationException>(() =>
                EngineManifest.DefineEngine(Toy() with { Screens = declared })
            );
            Assert.Equal("INVALID_CONFIG", refused.Code);
            Assert.Contains($"screens.{member} must be a function", refused.Message, StringComparison.Ordinal);
        }

        Assert.Contains(
            "declares screens without observe",
            Assert
                .Throws<ConfigurationException>(() => EngineManifest.DefineEngine(Bare() with { Screens = screens }))
                .Message,
            StringComparison.Ordinal
        );
    }

    /// <summary>
    /// Partial: upstream also refuses a members value that is no function and an unknown key, which the typed <see cref="EngineMembersSpec"/> cannot
    /// spell.
    /// </summary>
    [Fact]
    public void Partial_Takes_context_members_on_any_engine_and_screen_members_only_beside_screens()
    {
        var screens = new EngineScreensSpec
        {
            List = _ => Task.FromResult<IReadOnlyList<EngineScreen>>([]),
            Activate = (_, _) => Task.CompletedTask,
            Close = (_, _) => Task.CompletedTask,
        };
        var member = new Func<object>(() => new object());

        Assert.NotNull(
            EngineManifest
                .DefineEngine(Toy() with { Members = new EngineMembersSpec { Context = member } })
                .Members!.Context
        );
        var both = EngineManifest.DefineEngine(
            Toy() with
            {
                Screens = screens,
                Members = new EngineMembersSpec { Context = member, Screen = member },
            }
        );
        Assert.NotNull(both.Members!.Context);
        Assert.NotNull(both.Members.Screen);
        Assert.Null(EngineManifest.DefineEngine(Toy()).Members);
        var refused = Assert.Throws<ConfigurationException>(() =>
            EngineManifest.DefineEngine(Toy() with { Members = new EngineMembersSpec { Screen = member } })
        );
        Assert.Equal("INVALID_CONFIG", refused.Code);
        Assert.Contains("declares members.screen without screens", refused.Message, StringComparison.Ordinal);
        // `context` is a core fixture now: an engine adds to it through `members`, never by contributing a fixture of that name.
        var shadowing = Assert.Throws<ConfigurationException>(() =>
            EngineManifest.DefineEngine(
                Toy() with
                {
                    Fixtures = new Dictionary<string, Delegate> { ["context"] = member },
                }
            )
        );
        Assert.Equal("INVALID_CONFIG", shadowing.Code);
    }

    /// <summary>
    /// Partial: upstream binds <c>sibling</c> to the spec as its <c>this</c> and refuses one that is not a function; C# types it as a delegate and a
    /// closure binds it, so the declared sibling is kept and runs.
    /// </summary>
    [Fact]
    public void Partial_Keeps_a_declared_sibling_bound_to_the_spec()
    {
        var spec = Toy() with { Sibling = () => EngineManifest.DefineEngine(Toy() with { Version = "1.0.0-bound" }) };

        var handle = EngineManifest.DefineEngine(spec);

        Assert.Equal("1.0.0-bound", handle.Sibling!().Version);
        Assert.Null(EngineManifest.DefineEngine(Toy()).Sibling);
    }

    /// <summary>
    /// Partial: upstream calls each hook with the spec as its <c>this</c> and checks that a class instance's methods are found. C# delegates
    /// close over the spec, so the binding is the closure, and the call is checked to run.
    /// </summary>
    [Fact]
    public async Task Partial_Binds_validate_prepare_finish_and_fixture_factories_to_the_spec()
    {
        var bound = new List<string>();
        var spec = Toy() with
        {
            Validate = (_, _) =>
            {
                bound.Add("validate");
            },
            Prepare = _ =>
            {
                bound.Add("prepare");
                return Task.FromResult<EnginePrepareResult?>(null);
            },
            Finish = _ =>
            {
                bound.Add("finish");
                return Task.CompletedTask;
            },
            Fixtures = new Dictionary<string, Delegate> { ["hello"] = new Action(() => bound.Add("fixture")) },
        };
        var handle = EngineManifest.DefineEngine(spec);

        handle.Validate!(new EngineAppDeclaration(), new EngineValidateOptions());
        await handle.Prepare!(null!);
        await handle.Finish!(null!);
        handle.Fixtures!["hello"].DynamicInvoke();

        Assert.Equal(["validate", "prepare", "finish", "fixture"], bound);
    }

    /// <summary>
    /// Partial: upstream also rejects a non-positive, fractional, NaN, and string workers value; C# types it as an <c>int?</c>, so only the
    /// zero and negative bounds can be spelled. The declared bound is copied.
    /// </summary>
    [Fact]
    public void Partial_Copies_a_declared_workers_bound_and_rejects_one_that_is_not_a_positive_integer()
    {
        Assert.Equal(2, EngineManifest.DefineEngine(Toy() with { Workers = 2 }).Workers);
        Assert.Null(EngineManifest.DefineEngine(Toy()).Workers);
        foreach (var workers in new[] { 0, -1 })
        {
            Assert.Contains(
                "workers must be a positive safe integer",
                Assert
                    .Throws<ConfigurationException>(() => EngineManifest.DefineEngine(Toy() with { Workers = workers }))
                    .Message,
                StringComparison.Ordinal
            );
        }
    }

    [Fact]
    public void Requires_a_version_provenance_and_the_trace_cache_key_depend_on_it()
    {
        Assert.Contains(
            "version",
            Assert
                .Throws<ConfigurationException>(() => EngineManifest.DefineEngine(Toy() with { Version = "" }))
                .Message,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "version must be a non-empty string",
            Assert
                .Throws<ConfigurationException>(() => EngineManifest.DefineEngine(Toy() with { Version = null }))
                .Message,
            StringComparison.Ordinal
        );
    }

    // Skipped upstream cases, named in the PR with the reason:
    //  - "refuses an app declaration, which the target makes now, and closes the session manifest": an object literal's unknown key and a
    //    JavaScript value's type; a C# record has no key to add and no type to mismatch.
    //  - "rejects unknown keys, pointing tools at the agent": the same reason, for the key `tools`.
    //  - "accepts the trace hooks an engine published before their removal declares, and never offers them": the port declares no retired hooks,
    //    and a typed record cannot receive an unknown property.
    //  - "accepts a class instance: prototype methods are found and bound to the body": JavaScript prototype lookup; C# has no equivalent, and a
    //    class's methods are bound by its delegates.
}

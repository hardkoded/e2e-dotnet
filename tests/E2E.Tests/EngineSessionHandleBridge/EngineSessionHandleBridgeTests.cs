// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Reports;

namespace E2E.Tests.EngineSessionHandleBridge;

/// <summary>
/// .NET-only (#3459): the temporary bridge that opens an <see cref="EngineHandle"/> as the <see cref="EngineSessionHandle"/> of contract v2. No upstream
/// <c>it</c> covers it: upstream's engines are handles already.
/// </summary>
public sealed class EngineSessionHandleBridgeTests
{
    private static EngineHandle Define(EngineSpec spec) =>
        EngineManifest.DefineEngine(spec with { Name = "bridged", Version = "1", Platform = "web" });

    private static readonly EngineCall Call = new(
        CancellationToken.None,
        TimeSpan.FromSeconds(5),
        OperationOrigin.Test
    );

    [Fact]
    public void ForwardsTheHandlesValidateDoctorAndSecretsToTheEngine()
    {
        var secret = Secret.Create("token", "token-value");
        Func<EngineDoctorInfo, Task<IReadOnlyList<EngineDoctorCheck>>> doctor = _ =>
            Task.FromResult<IReadOnlyList<EngineDoctorCheck>>([]);
        Action<EngineAppDeclaration, EngineValidateOptions> validate = (_, _) => { };
        var define = Define(
            new EngineSpec
            {
                AppIdentity = (_, _) => "test-app",
                Doctor = doctor,
                Validate = validate,
                Secrets = [secret],
            }
        );

        var engine = EngineHandleBridge.ToEngine(
            "bridged",
            "1",
            "web",
            define,
            null,
            new BridgeStart("run", "target"),
            _ => throw new InvalidOperationException()
        );

        Assert.Same(doctor, engine.Doctor);
        Assert.Same(validate, engine.Validate);
        Assert.Equal([secret], engine.Secrets);
    }

    [Fact]
    public void DeclaresNothingBeyondDisposeForAnEngineWithoutMembers()
    {
        var handle = EngineHandleBridge.ToSessionHandle(Define(new EngineSpec { AppIdentity = (_, _) => "test-app" }));

        Assert.Null(handle.Observe);
        Assert.Null(handle.Perform);
        Assert.Null(handle.Actions);
        Assert.Null(handle.Navigate);
        Assert.Null(handle.Keyboard);
        Assert.Null(handle.Screens);
        Assert.Null(handle.Storage);
        Assert.Null(handle.Artifacts);
        Assert.NotNull(handle.Dispose);
        Assert.Null(EngineResults.HandleShapeProblem(handle));
    }

    [Fact]
    public async Task CarriesTheCallsScreenAndOriginToTheEnginesOperation()
    {
        OperationContext? seen = null;
        var handle = EngineHandleBridge.ToSessionHandle(
            Define(
                new EngineSpec
                {
                    AppIdentity = (_, _) => "test-app",
                    Observe = (operation, _) =>
                    {
                        seen = operation;
                        return Task.FromResult(
                            new EngineSnapshot(
                                new SemanticNode(new NodeRef("root", "")),
                                new ViewportSize { Width = 1, Height = 1 }
                            )
                        );
                    },
                }
            )
        );

        await handle.Observe!(null, Call with { ScreenId = "s2", Origin = OperationOrigin.Agent });

        Assert.NotNull(seen);
        Assert.Equal("s2", seen.Screen);
        Assert.Equal(OperationOrigin.Agent, seen.Origin);
        Assert.Equal(TimeSpan.FromSeconds(5), seen.Timeout);
    }

    [Fact]
    public async Task NavigatesWithOpenOrWithOpenLinkWhenTheEngineOpensNoUrl()
    {
        var opened = new List<string>();
        var web = EngineHandleBridge.ToSessionHandle(
            Define(
                new EngineSpec
                {
                    AppIdentity = (_, _) => "test-app",
                    Session = new EngineSessionSpec
                    {
                        Open = (url, _) =>
                        {
                            opened.Add("open " + url);
                            return Task.CompletedTask;
                        },
                    },
                }
            )
        );
        var device = EngineHandleBridge.ToSessionHandle(
            Define(
                new EngineSpec
                {
                    AppIdentity = (_, _) => "test-app",
                    Session = new EngineSessionSpec
                    {
                        OpenLink = (url, _) =>
                        {
                            opened.Add("link " + url);
                            return Task.CompletedTask;
                        },
                    },
                }
            )
        );

        await web.Navigate!(new EngineNavigateOptions("/a"), Call);
        await device.Navigate!(new EngineNavigateOptions("app://b"), Call);

        Assert.Equal(["open /a", "link app://b"], opened);
    }

    [Fact]
    public async Task JoinsAKeyWithItsModifiersIntoTheKeyGrammar()
    {
        var pressed = new List<string>();
        var handle = EngineHandleBridge.ToSessionHandle(
            Define(
                new EngineSpec
                {
                    AppIdentity = (_, _) => "test-app",
                    Observe = (_, _) => throw new InvalidOperationException(),
                    Keyboard = new EngineKeyboardSpec
                    {
                        Type = (_, _, _) => Task.CompletedTask,
                        Press = (key, _) =>
                        {
                            pressed.Add(key);
                            return Task.CompletedTask;
                        },
                    },
                }
            )
        );

        await handle.Keyboard!.Press!(new EnginePressOptions("a"), Call);
        await handle.Keyboard.Press!(
            new EnginePressOptions("a") { Modifiers = [KeyModifier.Control, KeyModifier.Shift] },
            Call
        );

        Assert.Equal(["a", "Control+Shift+a"], pressed);
    }

    [Fact]
    public async Task EndsTheAttemptWhenTheHandleIsDisposed()
    {
        var ended = false;
        var handle = EngineHandleBridge.ToSessionHandle(
            Define(
                new EngineSpec
                {
                    AppIdentity = (_, _) => "test-app",
                    EndAttempt = _ =>
                    {
                        ended = true;
                        return Task.CompletedTask;
                    },
                }
            )
        );

        await handle.Dispose!(new EngineDisposeOptions());

        Assert.True(ended);
    }

    [Fact]
    public async Task DeclaresOpenAppForAPinnedAppAndNavigateOnlyWhereItOpensLinks()
    {
        var launched = 0;
        Task Restart(OperationContext _)
        {
            launched++;
            return Task.CompletedTask;
        }

        var web = EngineHandleBridge.ToSessionHandle(
            Define(
                new EngineSpec
                {
                    AppIdentity = (_, _) => "test-app",
                    Session = new EngineSessionSpec { Open = (_, _) => Task.CompletedTask, Restart = Restart },
                }
            )
        );
        var kiosk = EngineHandleBridge.ToSessionHandle(
            Define(
                new EngineSpec
                {
                    AppIdentity = (_, _) => "test-app",
                    Session = new EngineSessionSpec { Restart = Restart },
                }
            )
        );
        var device = EngineHandleBridge.ToSessionHandle(
            Define(
                new EngineSpec
                {
                    AppIdentity = (_, _) => "test-app",
                    Session = new EngineSessionSpec { Restart = Restart, OpenLink = (_, _) => Task.CompletedTask },
                }
            )
        );

        Assert.Null(web.OpenApp);
        Assert.NotNull(web.Navigate);
        Assert.NotNull(kiosk.OpenApp);
        Assert.Null(kiosk.Navigate);
        Assert.NotNull(device.OpenApp);
        Assert.NotNull(device.Navigate);

        await kiosk.OpenApp!(null, Call);

        Assert.Equal(1, launched);
    }
}

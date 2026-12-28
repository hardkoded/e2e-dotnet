// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Reports;

namespace E2E.Tests.HandleSessionGuards;

/// <summary>
/// Upstream: packages/e2e/tests/unit/handle-session-guards.test.ts, <c>describe('HandleSession.open refuses a half-declared handle')</c>. Partial: the
/// port opens through <see cref="EngineSessionFactory.OpenHandleAsync"/>, which holds the handle to the contract; the session adapter that reads
/// <c>session.actions</c>, <c>captureState</c> and <c>artifacts.startVideo</c> over it lands with #3282 and #3284. The <c>null</c>/<c>string</c> group
/// cases (<c>a startVideo that is not a function</c>, <c>a stopVideo that is not a function</c>, <c>a measureViewportIntersection that is not a function</c>, <c>a non-string action kind</c>, <c>an undefined action kind</c>, <c>a sparse actions.kinds array</c>, <c>a null keyboard</c>, <c>a null screens</c>, <c>a null storage</c>, <c>a null artifacts</c>, <c>a null actions beside perform</c>,
/// <c>a string pointerActions</c>) cannot be written: a C# group is a typed record, so a wrong kind of value does not compile. The throwing getter case
/// (<c>disposes a handle whose members throw when read</c>) is written with an <c>Actions.Kinds</c> list whose <c>Count</c> throws, the member of a
/// handle an engine controls here.
/// </summary>
public sealed class HandleSessionOpenRefusesAHalfDeclaredHandleTests
{
    private static readonly Func<EngineCall, Task> Noop = _ => Task.CompletedTask;

    public static IEnumerable<object[]> HalfDeclared() =>
        [
            [
                "perform without actions",
                new EngineSessionHandle { Perform = (_, _, _) => Task.CompletedTask },
                "must declare perform and actions together",
            ],
            [
                "actions without perform",
                new EngineSessionHandle { Actions = new EngineActions { Kinds = ["tap"] } },
                "must declare perform and actions together",
            ],
            [
                "perform with no action kinds",
                new EngineSessionHandle
                {
                    Perform = (_, _, _) => Task.CompletedTask,
                    Actions = new EngineActions { Kinds = [] },
                },
                "must give perform with a non-empty actions.kinds",
            ],
            [
                "performAt without pointerActions",
                new EngineSessionHandle { PerformAt = (_, _, _) => Task.CompletedTask },
                "must declare performAt and pointerActions together",
            ],
            [
                "pointerActions with no kinds",
                new EngineSessionHandle
                {
                    PerformAt = (_, _, _) => Task.CompletedTask,
                    PointerActions = new EnginePointerActions { Kinds = [] },
                },
                "must give performAt with a non-empty pointerActions.kinds",
            ],
            [
                "keyboard without press",
                new EngineSessionHandle { Keyboard = new EngineKeyboard { Type = (_, _) => Task.CompletedTask } },
                "declares keyboard without keyboard.press()",
            ],
            [
                "screens without close",
                new EngineSessionHandle
                {
                    Screens = new EngineScreens
                    {
                        List = _ => Task.FromResult<IReadOnlyList<EngineScreen>>([]),
                        Focus = (_, _) => Task.CompletedTask,
                    },
                },
                "declares screens without screens.close()",
            ],
            [
                "screens without observe",
                new EngineSessionHandle
                {
                    Screens = new EngineScreens
                    {
                        List = _ => Task.FromResult<IReadOnlyList<EngineScreen>>([]),
                        Focus = (_, _) => Task.CompletedTask,
                        Close = (_, _) => Task.CompletedTask,
                    },
                },
                "declares screens without observe",
            ],
            [
                "storage without set",
                new EngineSessionHandle
                {
                    Storage = new EngineStorage
                    {
                        Get = _ => Task.FromResult(new EngineStorageData(Blob.FromBytes([]))),
                    },
                },
                "declares storage without storage.set()",
            ],
            [
                "artifacts without screenshot",
                new EngineSessionHandle { Artifacts = new EngineArtifacts() },
                "declares artifacts without artifacts.screenshot()",
            ],
            [
                "an unknown action kind",
                new EngineSessionHandle
                {
                    Perform = (_, _, _) => Task.CompletedTask,
                    Actions = new EngineActions { Kinds = ["tap", "teleport"] },
                },
                "declares actions.kinds with an unknown kind \"teleport\"",
            ],
            [
                "an unknown pointer action kind",
                new EngineSessionHandle
                {
                    PerformAt = (_, _, _) => Task.CompletedTask,
                    PointerActions = new EnginePointerActions { Kinds = ["tap", "pinch"] },
                },
                "declares pointerActions.kinds with an unknown kind \"pinch\"",
            ],
            [
                "measureViewportIntersection without locate",
                new EngineSessionHandle
                {
                    MeasureViewportIntersection = (_, _) =>
                        Task.FromResult(new global::E2E.Engine.ViewportIntersection(true, 1)),
                },
                "declares measureViewportIntersection without locate",
            ],
            [
                "startVideo without stopVideo",
                new EngineSessionHandle
                {
                    Artifacts = new EngineArtifacts
                    {
                        Screenshot = (_, _) => Task.FromResult(Blob.FromBytes([], "image/png")),
                        StartVideo = Noop,
                    },
                },
                "must declare artifacts.startVideo and stopVideo together",
            ],
        ];

    private static Engine<object?> ToyEngine(EngineSessionHandle members, List<string> disposed) =>
        new()
        {
            AppIdentity = (_, _) => "test-app",
            Name = "toy",
            Version = "1.0.0",
            Platform = "toy",
            Start = _ =>
                Task.FromResult(
                    new EngineWorker
                    {
                        Open = _ =>
                            Task.FromResult(
                                members with
                                {
                                    Dispose = _ =>
                                    {
                                        disposed.Add("handle");
                                        return Task.CompletedTask;
                                    },
                                }
                            ),
                        Dispose = _ => Task.CompletedTask,
                    }
                ),
        };

    private static async Task<EngineSessionHandle> OpenOverAsync(EngineSessionHandle members, List<string> disposed)
    {
        var engine = ToyEngine(members, disposed);
        var worker = await EngineManifest.StartAsync(engine, new EngineStartOptions<object?> { OnEvent = _ => { } });
        return await EngineSessionFactory.OpenHandleAsync(worker, engine.Name, new EngineOpenOptions());
    }

    [Theory]
    [MemberData(nameof(HalfDeclared))]
    public async Task Half_declared_handles_are_refused_and_disposed(
        string name,
        EngineSessionHandle members,
        string problem
    )
    {
        Assert.NotEmpty(name);
        var disposed = new List<string>();

        var error = await Assert.ThrowsAsync<EngineException>(() => OpenOverAsync(members, disposed));

        Assert.Equal("ENGINE_FAILURE", error.Code);
        Assert.Equal($"engine toy opened a handle that {problem}", error.Message);
        Assert.Equal(["handle"], disposed);
    }

    [Fact]
    public async Task Partial_opens_a_handle_whose_groups_are_whole()
    {
        var handle = await OpenOverAsync(
            new EngineSessionHandle
            {
                Perform = (_, _, _) => Task.CompletedTask,
                Actions = new EngineActions { Kinds = ["tap"] },
                Keyboard = new EngineKeyboard
                {
                    Type = (_, _) => Task.CompletedTask,
                    Press = (_, _) => Task.CompletedTask,
                },
                Storage = new EngineStorage
                {
                    Get = _ => Task.FromResult(new EngineStorageData(Blob.FromBytes([1]))),
                    Set = (_, _) => Task.CompletedTask,
                },
                Artifacts = new EngineArtifacts
                {
                    Screenshot = (_, _) => Task.FromResult(Blob.FromBytes([1], "image/png")),
                    StartVideo = Noop,
                    StopVideo = _ => Task.FromResult<IReadOnlyList<VideoSegment>>([]),
                },
            },
            []
        );

        Assert.Equal(["tap"], handle.Actions!.Kinds);
        Assert.NotNull(handle.Storage!.Get);
        Assert.NotNull(handle.Artifacts!.StartVideo);
    }

    [Fact]
    public async Task Disposes_a_handle_whose_members_throw_when_read_and_refuses_it()
    {
        var disposed = new List<string>();
        var members = new EngineSessionHandle
        {
            Perform = (_, _, _) => Task.CompletedTask,
            Actions = new EngineActions { Kinds = new ThrowingList() },
        };

        var error = await Assert.ThrowsAsync<EngineException>(() => OpenOverAsync(members, disposed));

        Assert.Equal("ENGINE_FAILURE", error.Code);
        Assert.Equal("engine toy opened a handle that could not be read: getter exploded", error.Message);
        Assert.Equal(["handle"], disposed);
    }

    private sealed class ThrowingList : IReadOnlyList<string>
    {
        public int Count => throw new OperationCanceledException("getter exploded");

        public string this[int index] => throw new NotSupportedException();

        public IEnumerator<string> GetEnumerator() => throw new NotSupportedException();

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    [Fact]
    public async Task A_handle_without_dispose_is_refused_and_an_engine_without_start_opens_a_declaration_free_handle()
    {
        var empty = await EngineManifest.StartAsync(
            new Engine<object?>
            {
                AppIdentity = (_, _) => "test-app",
                Name = "toy",
                Version = "1",
                Platform = "none",
            },
            new EngineStartOptions<object?> { OnEvent = _ => { } }
        );
        var handle = await EngineSessionFactory.OpenHandleAsync(empty, "toy", new EngineOpenOptions());
        Assert.Null(handle.Observe);
        Assert.Null(handle.Actions);
        Assert.NotNull(handle.Dispose);

        var broken = new EngineWorker
        {
            Open = _ => Task.FromResult(new EngineSessionHandle()),
            Dispose = _ => Task.CompletedTask,
        };
        var error = await Assert.ThrowsAsync<EngineException>(() =>
            EngineSessionFactory.OpenHandleAsync(broken, "toy", new EngineOpenOptions())
        );
        Assert.Equal("ENGINE_FAILURE", error.Code);
        Assert.Equal("engine toy opened a handle without dispose()", error.Message);
    }
}

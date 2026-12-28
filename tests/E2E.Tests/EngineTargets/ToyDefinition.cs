// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.EngineTargets;

/// <summary>Upstream's <c>toyEngine</c> with a locate and a prepare that returns two resources: a v2 engine over a counter and a button.</summary>
internal sealed class ToyDefinition
{
    private readonly List<string> _lifecycle = [];
    private int _count;

    public ToyDefinition(bool failPrepare = false) =>
        Engine = new Engine<object>
        {
            Name = "toy-device",
            Version = "1.0.0",
            Platform = "ios",
            AppIdentity = (_, _) => "toy-device",
            Prepare = async options =>
            {
                Record("prepare");
                options.OnEvent(new EngineEvent.Notice("provisioning toy devices for " + options.TargetName));
                if (failPrepare)
                {
                    throw new InvalidOperationException("toolchain missing");
                }

                await Task.Delay(50);
                return new EnginePrepareResult<object>
                {
                    Workers = ["sim-a", "sim-b"],
                    Dispose = _ => Done("prepare.dispose"),
                };
            },
            Start = start =>
            {
                Record("start");
                Booted = (string?)start.Worker;
                start.OnEvent(new EngineEvent.Notice("booted " + (Booted ?? "no device")));
                return Task.FromResult(
                    new EngineWorker
                    {
                        Open = _ =>
                        {
                            Record("open");
                            return Task.FromResult(Session());
                        },
                        Dispose = _ => Done("dispose"),
                    }
                );
            },
        };

    public Engine<object> Engine { get; }

    public string? Booted { get; private set; }

    public IReadOnlyList<string> Lifecycle
    {
        get
        {
            lock (_lifecycle)
            {
                return [.. _lifecycle];
            }
        }
    }

    private EngineSessionHandle Session() =>
        new()
        {
            Observe = (_, _) =>
                Task.FromResult(
                    new EngineSnapshot(
                        new SemanticNode(new NodeRef("root", ""), Role: "generic", Children: Nodes()),
                        new E2E.Reports.ViewportSize { Width = 390, Height = 844 }
                    )
                ),
            Locate = (expression, _) =>
                Task.FromResult<IReadOnlyList<SemanticNode>>([
                    .. LocatorResolver.Resolve(
                        new Observation { Route = "/", Roots = Nodes() },
                        expression,
                        expression.IncludeHidden
                    ),
                ]),
            Actions = new EngineActions { Kinds = ["tap", "fill", "press", "selectOption"] },
            Perform = (node, action, _) =>
            {
                if (node.Id != "increment" || action is not LocatorAction.Tap)
                {
                    throw new InvalidOperationException($"cannot {action.GetType().Name} node {node.Id}");
                }

                Interlocked.Increment(ref _count);
                return Task.CompletedTask;
            },
            OpenApp = (_, _) => Done("restart"),
            Dispose = _ => Done("close"),
        };

    private IReadOnlyList<SemanticNode> Nodes() =>
        [
            new SemanticNode(
                new NodeRef("counter", ""),
                Role: "status",
                Name: "count",
                Text: Volatile.Read(ref _count).ToString(System.Globalization.CultureInfo.InvariantCulture)
            ),
            new SemanticNode(new NodeRef("increment", ""), Role: "button", Name: "Increment"),
        ];

    private void Record(string step)
    {
        lock (_lifecycle)
        {
            _lifecycle.Add(step);
        }
    }

    private Task Done(string step)
    {
        Record(step);
        return Task.CompletedTask;
    }
}

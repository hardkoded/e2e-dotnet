// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Mobile;

/// <summary>
/// The agent-device engine for e2e: a mobile body built with the public <see cref="EngineManifest.DefineEngine"/>, validated by the same
/// rules and graded by the same capabilities as any other engine. Upstream's <c>mobile()</c> in <c>@e2e-dev/mobile</c> <c>engine.ts</c>; it
/// contributes the <c>device</c> fixture the way the browser engine contributes <c>browser</c>. .NET-only holder name: C# has no free
/// functions. The handle runs over <see cref="MobileEngineAdapter"/>, the in-tree <see cref="IEngine"/> that owns the device pool and the
/// device sessions, until #3048 retires <see cref="IEngine"/>.
/// </summary>
public static class MobileEngine
{
    /// <summary>The engine's name, <c>mobile</c>.</summary>
    public const string Name = "mobile";

    /// <summary>The name of the fixture the engine contributes, <see cref="Device"/>.</summary>
    public const string FixtureName = "device";

    /// <summary>The version of the engine, as upstream's <c>@e2e-dev/mobile</c> numbers the surface this one follows.</summary>
    public const string EngineVersion = MobileEngineAdapter.EngineVersion;

    /// <summary>
    /// Creates one agent-device engine: one device session per worker; a test launches the pinned app with <c>app.open()</c>. Upstream's
    /// <c>mobile(options)</c>. The handle declares the device's <c>selectsDevice</c>, <c>grantsAllPermissions</c>, and
    /// <c>launchArgumentValues</c>, serves one worker per device the options name, and keeps its worker fixtures across attempts
    /// (<see cref="EngineIsolation.Worker"/>): a device keeps permissions, keychain, and installed apps from one attempt to the next.
    /// </summary>
    /// <param name="options">The engine's options. Needs a platform.</param>
    /// <exception cref="ConfigurationException"><c>INVALID_CONFIG</c>: the options are invalid.</exception>
    public static EngineHandle Create(MobileOptions options) => Create(new MobileEngineAdapter(options));

    /// <summary>The engine over the in-tree engine that owns the pool and starts the device sessions: the seam unit tests script. .NET-only (removed with <see cref="IEngine"/>).</summary>
    internal static EngineHandle Create(MobileEngineAdapter engine)
    {
        ArgumentNullException.ThrowIfNull(engine);
        EngineInitInfo? init = null;
        return EngineHandleAdapter.ToHandle(
            engine,
            async context =>
            {
                ArgumentNullException.ThrowIfNull(context);
                return await engine
                    .StartAsync(
                        new MobileStartInfo
                        {
                            TargetName = init?.TargetName ?? engine.Options.TargetName,
                            WorkerSlot = init?.WorkerSlot ?? 0,
                            HostId = init?.HostId,
                            AttemptId = context.AttemptId,
                            ProjectRoot = init?.ProjectRoot ?? Directory.GetCurrentDirectory(),
                            Env = init?.Env ?? new Dictionary<string, string?>(),
                            Log = init?.Log ?? (static _ => { }),
                            ArtifactsDir = context.ArtifactsDir,
                            // A screen the engine reports for the trace is display-only: its refs are never kept, so none can be acted on.
                            Screen = context.Screen is { } screen
                                ? observation =>
                                    screen(EngineHandleAdapter.ToSnapshot(observation, node => node.Ref.Id))
                                : null,
                            Environment = context.Environment,
                        },
                        context.Signal
                    )
                    .ConfigureAwait(false);
            },
            spec =>
                spec with
                {
                    Name = Name,
                    Workers = engine.Pool.Size,
                    // `e2e run --device` names the device `prepare` binds; a provider's leases have none to name.
                    SelectsDevice = engine.Pool.SelectsDevice ? true : null,
                    // A device keeps permissions, keychain, and installed apps from one attempt to the next, so `device`, `app`, and `screen`
                    // are worker fixtures: `beforeAll` and `afterAll` can drive them.
                    Isolation = EngineIsolation.Worker,
                    Init = info =>
                    {
                        ArgumentNullException.ThrowIfNull(info);
                        init = info;
                        return Task.CompletedTask;
                    },
                }
        );
    }
}

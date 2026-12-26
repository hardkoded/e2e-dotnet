// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.Versioning;
using E2E.Argent.Mobile;
using E2E.Engine;
using E2E.Mobile;
using E2E.Mobile.NUnit;

namespace ArgentTestbed;

/// <summary>
/// Maps to <c>apps/argent-testbed/e2e.config.ts</c>: the <c>ios</c> target runs <c>mobile({ platform: 'ios', device: argent() })</c>
/// and one worker. Every test class shares one engine, so one Argent Cloud machine and simulator serves the run, and the run
/// releases it when the process ends. .NET-only: upstream's config holds the provider, and a test base class takes its place here.
/// </summary>
[UnsupportedOSPlatform("windows")]
public abstract class ArgentTestbedTest : MobileAppTest
{
    private static readonly Lock EngineLock = new();
    private static Engine<MobileWorkerData>? s_engine;

    protected override IEngineDefinition? CreateEngineDefinition() => SharedEngine();

    /// <summary>The device tools bind the engine the tests run.</summary>
    protected override IReadOnlyDictionary<string, AgentTool>? AgentTools => MobileTools.Create(SharedEngine());

    private Engine<MobileWorkerData> SharedEngine()
    {
        lock (EngineLock)
        {
            return s_engine ??= MobileEngine.Create(CreateMobileOptions(new ArgentDevices()));
        }
    }
}

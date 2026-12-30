// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.MobileExperimental.Tests.Helpers;

/// <summary>.NET-only: a run of in-memory tests on a mobile engine. Upstream's tool-pixels test writes a test file and calls <c>run</c>.</summary>
internal static class MobileRun
{
    public static async Task<RunOutcome> RunAsync(
        Engine<MobileResource> engine,
        IReadOnlyList<InMemoryTest> tests,
        IReadOnlyDictionary<string, AgentOptions>? agents = null
    )
    {
        var project = Directory.CreateTempSubdirectory("e2e-mobile-run-").FullName;
        try
        {
            return await Runner.RunAsync(
                new RunOptions
                {
                    Cwd = project,
                    Tests = new InMemoryTests("tests/mobile.e2e", tests),
                    RawConfig =
                        "{\"targets\":[{\"name\":\"mobile\",\"platform\":\""
                        + engine.Platform
                        + "\",\"app\":{\"bundleId\":\""
                        + ScreenHelpers.SettingsId
                        + "\"}}],\"cache\":\"off\"}",
                    DeclaredEngines = new Dictionary<string, Engine<object>> { ["mobile"] = engine.AsDefinition() },
                    Agents = agents,
                    Env = new Dictionary<string, string?> { ["CI"] = "" },
                }
            );
        }
        finally
        {
            Directory.Delete(project, recursive: true);
        }
    }
}

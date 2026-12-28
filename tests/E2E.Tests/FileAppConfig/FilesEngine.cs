// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Reports;

namespace E2E.Tests.FileAppConfig;

/// <summary>Upstream's <c>defineEngine({ name, version, spiVersion, start, validate })</c> of file-app-config.test.ts: an engine whose <c>validate</c> accepts any app, a file one included, unless it says otherwise.</summary>
internal sealed class FilesEngine(
    string name,
    Action<EngineAppDeclaration, EngineValidateOptions>? validate = null,
    Func<EngineAppDeclaration, string, string>? appIdentity = null
)
{
    /// <summary>This engine.</summary>
    public Engine<object> Engine =>
        TestEngines.Of(name, Open, platform: "web", version: "1.0.0", appIdentity: appIdentity, validate: validate);

    private static EngineSessionHandle Open() =>
        new()
        {
            Observe = (_, _) =>
                Task.FromResult(
                    new EngineSnapshot(
                        new SemanticNode(new NodeRef("root", ""), Role: "document"),
                        new ViewportSize { Width = 0, Height = 0 }
                    )
                ),
        };
}

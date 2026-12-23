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
    /// <summary>The handle of this engine.</summary>
    public EngineHandle Handle =>
        EngineManifest.DefineEngine(
            new EngineSpec
            {
                Name = name,
                AppIdentity = appIdentity ?? ((_, _) => "test-app"),
                Version = "1.0.0",
                Platform = "web",
                Observe = (context, options) =>
                    Task.FromResult(
                        new EngineSnapshot(
                            new SemanticNode(new NodeRef("root", ""), Role: "document"),
                            new ViewportSize { Width = 0, Height = 0 }
                        )
                    ),
                Validate = validate,
            }
        );
}

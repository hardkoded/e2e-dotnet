// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Reports;

namespace E2E.Tests.FileAppConfig;

/// <summary>Upstream's <c>defineEngine({ name, version, spiVersion, fileApps, observe, validateApp })</c> of file-app-config.test.ts: an engine that may declare it opens a file app.</summary>
internal sealed class FilesEngine(
    string name,
    bool fileApps,
    Action<EngineAppDeclaration, EngineAppCheckInfo>? validateApp = null
)
{
    /// <summary>The handle of this engine.</summary>
    public EngineHandle Handle =>
        EngineManifest.DefineEngine(
            new EngineSpec
            {
                Name = name,
                Version = "1.0.0",
                SpiVersion = EngineManifest.SpiVersion,
                Platform = "web",
                FileApps = fileApps ? true : null,
                Observe = (context, options) =>
                    Task.FromResult(
                        new EngineSnapshot(
                            new SemanticNode(new NodeRef("root", ""), Role: "document"),
                            new ViewportSize { Width = 0, Height = 0 }
                        )
                    ),
                ValidateApp = validateApp is null
                    ? null
                    : (app, info) =>
                    {
                        validateApp(app, info);
                        return null;
                    },
            }
        );
}

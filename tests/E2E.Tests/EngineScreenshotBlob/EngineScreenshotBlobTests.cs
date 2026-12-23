// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.Helpers;

namespace E2E.Tests.EngineScreenshotBlob;

/// <summary>
/// .NET-only: upstream has no <c>it</c> for what <c>createHandleSession</c> does with the <c>Blob</c> an engine's <c>artifacts.screenshot</c> answers
/// (numbering, label redaction and cut, the <c>ENGINE_FAILURE</c> for an empty one).
/// </summary>
public sealed class EngineScreenshotBlobTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("e2e-screenshot-blob-").FullName;

    public void Dispose()
    {
        Directory.Delete(_dir, recursive: true);
        GC.SuppressFinalize(this);
    }

    private ITargetSession Open(Func<Task<Blob>> screenshot) =>
        EngineSessionFactory.CreateEngineSession(
            new EngineSessionOptions
            {
                TargetName = "toy",
                ArtifactsDir = _dir,
                Redact = text => text.Replace("hunter2hunter2", "<secret:pw>", StringComparison.Ordinal),
                Engine = EngineHandleBridge.ToSessionHandle(
                    EngineManifest.DefineEngine(
                        new EngineSpec
                        {
                            AppIdentity = (_, _) => "test-app",
                            Name = "toy",
                            Version = "1",
                            Platform = "toy",
                            Observe = (_, _) => Task.FromResult(Snapshot.Of([Snapshot.Node("n1", "Save")])),
                            Artifacts = new EngineArtifactsSpec { Screenshot = (_, _) => screenshot() },
                        }
                    )
                ),
            }
        );

    [Fact]
    public async Task The_session_numbers_redacts_and_cuts_the_label_and_writes_the_blob()
    {
        var session = Open(() => Task.FromResult(Blob.FromBytes([1, 2, 3], "image/png")));
        var context = OperationContext.Test;
        Assert.Equal("screenshots/001-first_shot.png", await session.Artifacts.ScreenshotAsync("first shot", context));
        Assert.Equal("screenshots/002-screenshot.png", await session.Artifacts.ScreenshotAsync(null, context));
        Assert.Equal(
            "screenshots/003-after-_secret_pw_.png",
            await session.Artifacts.ScreenshotAsync("after-hunter2hunter2", context)
        );
        Assert.Equal([1, 2, 3], await File.ReadAllBytesAsync(Path.Combine(_dir, "screenshots", "001-first_shot.png")));
    }

    [Fact]
    public async Task An_empty_screenshot_is_ENGINE_FAILURE()
    {
        var session = Open(() => Task.FromResult(Blob.FromBytes([], "image/png")));
        var error = await Assert.ThrowsAsync<EngineException>(() =>
            session.Artifacts.ScreenshotAsync("x", OperationContext.Test)
        );
        Assert.Equal("ENGINE_FAILURE", error.Code);
        Assert.False(Directory.Exists(Path.Combine(_dir, "screenshots")));
    }
}

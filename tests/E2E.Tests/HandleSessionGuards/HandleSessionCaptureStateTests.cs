// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using E2E.Engine;
using E2E.Tests.Helpers;

namespace E2E.Tests.HandleSessionGuards;

/// <summary>Upstream: packages/e2e/tests/unit/handle-session-guards.test.ts, <c>describe('HandleSession.captureState')</c>.</summary>
public sealed class HandleSessionCaptureStateTests
{
    [Fact]
    public async Task Reads_a_file_backed_storage_blob_into_memory_so_it_stays_readable_once_the_engine_deletes_the_file()
    {
        var dir = Directory.CreateTempSubdirectory("e2e-storage-");
        try
        {
            var file = Path.Combine(dir.FullName, "state.bin");
            await File.WriteAllTextAsync(file, "cookies");
            var session = EngineSessionFactory.CreateEngineSession(
                new EngineSessionOptions
                {
                    Engine = new EngineSessionHandle
                    {
                        Dispose = _ => Task.CompletedTask,
                        Storage = new EngineStorage
                        {
                            Get = _ =>
                                Task.FromResult(
                                    new EngineStorageData(
                                        Blob.OpenAsBlob(file, "application/octet-stream"),
                                        "2030-01-01T00:00:00Z"
                                    )
                                ),
                            Set = (_, _) => Task.CompletedTask,
                        },
                    },
                    EngineName = "toy",
                    TargetName = "toy",
                }
            );

            var state = await session.CaptureState!(Snapshot.Operation);
            File.Delete(file);

            Assert.Equal("cookies", Encoding.UTF8.GetString(await state.Data.ToArrayAsync()));
            Assert.Equal("2030-01-01T00:00:00Z", state.ExpiresAt);
            Assert.Equal("application/octet-stream", state.Data.Type);
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }
}

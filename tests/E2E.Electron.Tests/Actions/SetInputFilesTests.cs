// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Electron.Tests.Support;
using E2E.Engine;
using E2E.Engine.InPage;
using ElectronActions = E2E.Electron.Actions;
using ElectronBudget = E2E.Electron.Budget;

namespace E2E.Electron.Tests.Actions;

/// <summary>Ported from <c>describe('setInputFiles')</c> in upstream's <c>packages/electron/tests/unit/actions.test.ts</c>.</summary>
public sealed class SetInputFilesTests : IDisposable
{
    private readonly List<string> _made = [];

    public void Dispose()
    {
        foreach (var directory in _made)
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>setInputFiles on a node, with no window: the paths are checked before the page is touched.</summary>
    private Task Upload(IReadOnlyList<string> paths)
    {
        var projectRoot = Path.Combine(Path.GetTempPath(), "e2e-electron-actions-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(projectRoot);
        _made.Add(projectRoot);
        var budget = new ElectronBudget(
            new OperationContext(OperationOrigin.Test) { Timeout = TimeSpan.FromSeconds(1) },
            "setInputFiles"
        );
        return ElectronActions.PerformOnNodeAsync(
            new ActionContext(null!, null!, projectRoot),
            null!,
            1,
            new LocatorAction.SetInputFiles(paths),
            budget
        );
    }

    [Fact]
    public async Task Refuses_a_path_the_file_system_cannot_read_as_the_tests_argument_as_a_missing_file()
    {
        var missing = await Assert.ThrowsAsync<TestException>(() => Upload(["missing.txt"]));
        Assert.Equal("INVALID_ARGUMENT", missing.Code);
        Assert.Matches("no file at", missing.Message);
        // ENAMETOOLONG on macOS and Linux; Windows reads a long name as missing.
        var long_ = await Assert.ThrowsAsync<TestException>(() => Upload([new string('x', 300)]));
        Assert.Equal("INVALID_ARGUMENT", long_.Code);
    }

    [Fact]
    public async Task Fails_a_folder_upload_on_Chromium_before_113_when_the_window_goes_away_while_the_input_takes_the_files()
    {
        var folder = Path.Combine(Path.GetTempPath(), "e2e-electron-folder-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        _made.Add(folder);
        var windows = new E2E.Electron.Windows();
        var window = windows.Add(
            new PageTarget(
                "1",
                AnsweringSession.Create(_ => new System.Text.Json.Nodes.JsonObject
                {
                    ["nodes"] = new System.Text.Json.Nodes.JsonArray(),
                }),
                "file:///1.html"
            )
        )!;
        var budget = new ElectronBudget(
            new OperationContext(OperationOrigin.Test) { Timeout = TimeSpan.FromSeconds(5) },
            "setInputFiles"
        );

        var error = await Assert.ThrowsAnyAsync<Exception>(() =>
            ElectronActions.PerformOnNodeAsync(
                new ActionContext(new ClosingDevTools(), windows, "/", ChromiumMajor: 108),
                window,
                1,
                new LocatorAction.SetInputFiles([folder]),
                budget
            )
        );

        Assert.Contains("Target closed", error.Message, StringComparison.Ordinal);
    }

    private sealed class ClosingDevTools : DevTools
    {
        public override Task<JsonElement> CallOnAsync(
            PageTarget page,
            int backendNodeId,
            string name,
            params object?[] args
        ) =>
            name switch
            {
                NodeOps.UploadSettled => Task.FromException<JsonElement>(
                    new InvalidOperationException("Target closed")
                ),
                NodeOps.FileInputState => Task.FromResult(JsonSerializer.SerializeToElement(new { kind = "ready" })),
                NodeOps.CheckFileInput => Task.FromResult(JsonSerializer.SerializeToElement(new { ok = true })),
                NodeOps.FileInputKind => Task.FromResult(
                    JsonSerializer.SerializeToElement(new { directory = true, multiple = false })
                ),
                _ => Task.FromResult(default(JsonElement)),
            };
    }
}

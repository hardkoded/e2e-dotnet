// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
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
}

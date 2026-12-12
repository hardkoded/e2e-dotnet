// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Bidi.Tests.Actions;

/// <summary>Ported from <c>describe('setInputFiles')</c> in upstream's <c>packages/bidi/tests/unit/actions.test.ts</c>.</summary>
public sealed class SetInputFilesTests : IDisposable
{
    /// <summary>
    /// .NET-only: the directory the paths are relative to. Upstream's is the package, <c>packages/bidi</c>, which holds a <c>tests</c>
    /// directory; this one holds the same.
    /// </summary>
    private readonly string _root = Directory.CreateTempSubdirectory("e2e-bidi-set-input-files-").FullName;

    public SetInputFilesTests() => Directory.CreateDirectory(Path.Combine(_root, "tests"));

    /// <summary>Runs <c>setInputFiles</c> with <paramref name="paths"/> relative to the package.</summary>
    private async Task<Exception?> SetInputFilesAsync(params string[] paths)
    {
        await using var offline = await ActionsFixtures.OfflineTabAsync();
        var budget = ActionsFixtures.BudgetFor("setInputFiles");
        var home = new NodeHome(offline.Tab, "top", "n1");
        var context = new ActionContext(_root, _ => home);
        return await Record.ExceptionAsync(() =>
            E2E.Bidi.Actions.PerformOnNodeAsync(context, home, new LocatorAction.SetInputFiles(paths), budget)
        );
    }

    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public async Task Refuses_a_directory_before_the_browser_attaches_it_as_a_file()
    {
        var failure = Assert.IsType<TestException>(await SetInputFilesAsync("tests"));
        Assert.Equal("INVALID_ARGUMENT", failure.Code);
        Assert.Matches("is a directory", failure.Message);
    }

    [Fact]
    public async Task Refuses_a_path_with_nothing_at_it()
    {
        var failure = Assert.IsType<TestException>(await SetInputFilesAsync("tests/no-such-file.txt"));
        Assert.Equal("INVALID_ARGUMENT", failure.Code);
        Assert.Matches("no file at", failure.Message);
    }
}

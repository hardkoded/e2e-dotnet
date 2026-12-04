// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Electron.Tests.Executable;

/// <summary>Ported from <c>describe('app.appPath')</c> in upstream's <c>packages/electron/tests/unit/executable.test.ts</c>.</summary>
public sealed class AppAppPathTests : IDisposable
{
    private readonly ExecutableRoot _scratch = new();

    private string Root => _scratch.Root;

    public void Dispose() => _scratch.Dispose();

    [Fact]
    public void Takes_a_main_script_or_a_directory_whose_main_script_exists_and_says_what_is_wrong_otherwise()
    {
        var app = Path.Combine(Root, "app");
        Directory.CreateDirectory(Path.Combine(app, "no-main"));
        File.WriteAllText(Path.Combine(app, "main.cjs"), "");
        File.WriteAllText(Path.Combine(app, "package.json"), "{\"main\":\"main.cjs\"}");
        File.WriteAllText(Path.Combine(app, "no-main", "package.json"), "{}");
        Assert.Null(ElectronExecutable.AppPathProblem(Root, "app"));
        Assert.Null(ElectronExecutable.AppPathProblem(Root, "app/main.cjs"));
        Assert.Matches("does not exist", ElectronExecutable.AppPathProblem(Root, "missing"));
        Assert.Matches(@"index\.js does not exist", ElectronExecutable.AppPathProblem(Root, "app/no-main"));
        // A package.json that starts with a byte order mark, which Electron reads past.
        Directory.CreateDirectory(Path.Combine(Root, "bom"));
        File.WriteAllText(Path.Combine(Root, "bom", "package.json"), "﻿{\"name\":\"bom\",\"main\":\"main.js\"}");
        File.WriteAllText(Path.Combine(Root, "bom", "main.js"), "");
        Assert.Null(ElectronExecutable.AppPathProblem(Root, "bom"));
    }
}

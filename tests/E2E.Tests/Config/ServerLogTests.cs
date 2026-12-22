// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.Config;

/// <summary><c>describe('server log')</c> of <c>config.test.ts</c>.</summary>
public sealed class ServerLogTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "e2e-server-log-project");

    [Fact]
    public async Task Accepts_a_relative_or_absolute_path_inside_the_project_root_when_the_server_starts()
    {
        Assert.False(await Started(".e2e/app.log"));
        Assert.False(await Started(Path.Combine(Root, ".e2e", "app.log")));
    }

    /// <summary>Partial: <c>Log</c> is a string, so upstream's number row does not compile.</summary>
    [Fact]
    public void Partial_Rejects_an_empty_log_path()
    {
        foreach (var log in new[] { "", "  " })
        {
            var error = Assert.Throws<ConfigurationException>(() => Server(log));
            Assert.StartsWith("server().log must be a non-empty path", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Rejects_a_log_path_that_leaves_the_project_root_or_names_the_root_itself_when_the_server_starts()
    {
        foreach (var log in new[] { "../app.log", Path.Combine(Path.GetTempPath(), "elsewhere.log"), "." })
        {
            Server(log);
            await Refused(log, Root);
        }
    }

    [Fact]
    public async Task Accepts_an_entry_whose_name_merely_starts_with_two_dots()
    {
        Assert.False(await Started("..logs/out.log"));
        Assert.False(await Started("..name"));
    }

    [Fact]
    public async Task Checks_containment_through_symlinks_and_accepts_a_symlinked_project_root()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var parent = Directory.CreateTempSubdirectory("e2e-log-root-").FullName;
        try
        {
            var root = Directory.CreateDirectory(Path.Combine(parent, "project")).FullName;
            var outside = Directory.CreateDirectory(Path.Combine(parent, "outside")).FullName;
            Directory.CreateSymbolicLink(Path.Combine(root, "escape"), outside);
            await Refused("escape/app.log", root);
            await Refused("escape/not/yet/created/app.log", root);
            Directory.CreateSymbolicLink(Path.Combine(root, "dangling"), Path.Combine(outside, "not-yet"));
            await Refused("dangling/app.log", root);
            Assert.False(await Started(".e2e/logs/app.log", root));
            var alias = Path.Combine(parent, "alias");
            Directory.CreateSymbolicLink(alias, root);
            Assert.False(await Started(".e2e/logs/app.log", alias));
            Assert.False(await Started(Path.Combine(alias, "app.log"), alias));
            await Refused("escape/app.log", alias);
        }
        finally
        {
            Directory.Delete(parent, recursive: true);
        }
    }

    private static Service Server(string log) =>
        Define.Server(
            new ServerOptions
            {
                Executable = "x",
                Port = 3000,
                Log = log,
            }
        );

    // Upstream's `startedLog`: the start of a server under an aborted signal, which checks the log and yields nothing.
    private static async Task<bool> Started(string log, string? root = null)
    {
        await using var running = Server(log)
            .Start(new ServiceStartContext(new CancellationToken(canceled: true)) { ProjectRoot = root ?? Root })
            .GetAsyncEnumerator();
        return await running.MoveNextAsync();
    }

    private static async Task Refused(string log, string root)
    {
        var error = await Assert.ThrowsAsync<ConfigurationException>(() => Started(log, root));
        Assert.StartsWith(
            "server().log must be a file inside the project root",
            error.Message,
            StringComparison.Ordinal
        );
    }
}

// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;

namespace E2E.Tests.SinceLastRun;

/// <summary>Upstream's helpers of <c>tests/unit/since-last-run.test.ts</c>: a project in a throwaway directory and the record it keeps.</summary>
internal static class SinceLastRunKit
{
    /// <summary>The digest of the config every project here runs under (upstream's <c>DIGEST</c>).</summary>
    public static readonly string Digest = new('d', 64);

    /// <summary>The config of the project at <paramref name="cwd"/>: its output at <c>.e2e</c> and its cache at <c>.e2e/cache</c> there.</summary>
    public static ResolvedConfig ConfigOf(
        string cwd,
        bool ignoreSnapshots = false,
        IReadOnlyList<ResolvedTarget>? targets = null
    )
    {
        var output = Path.Combine(cwd, ".e2e");
        return new ResolvedConfig
        {
            ProjectRoot = cwd,
            ConfigPath = Path.Combine(cwd, "e2e.config.ts"),
            Output = output,
            Cache = new CacheConfig { Mode = CacheMode.Off, Directory = Path.Combine(output, "cache") },
            ConfigDigest = Digest,
            IgnoreSnapshots = ignoreSnapshots,
            Targets = targets ?? [],
        };
    }

    /// <summary>Measures the project at <paramref name="cwd"/> (upstream's <c>measure</c>).</summary>
    public static Task<E2E.SinceLastRun> MeasureAsync(
        string cwd,
        CancellationToken interrupt = default,
        TimeSpan? budget = null,
        bool ignoreSnapshots = false
    ) => SinceLastRunRecord.MeasureSinceLastRunAsync(ConfigOf(cwd, ignoreSnapshots), interrupt, budget);

    /// <summary>Writes <paramref name="content"/> as the record of the project at <paramref name="cwd"/> (upstream's <c>writeRecord</c>).</summary>
    public static void WriteRecord(string cwd, string content)
    {
        Directory.CreateDirectory(Path.Combine(cwd, ".e2e"));
        File.WriteAllText(Path.Combine(cwd, ".e2e", "since-last-run.json"), content);
    }

    /// <summary>The files a tree holds (upstream's <c>filesIn</c>).</summary>
    public static string[] FilesIn(string dir, string tree) =>
        GitRepo.RunGit(dir, "ls-tree", "-r", "--name-only", tree).Split('\n');

    /// <summary>The JSON <paramref name="node"/> says, as the record file holds it.</summary>
    public static string Json(JsonNode node) => node.ToJsonString();
}

/// <summary>Throwaway directories that go with the test (upstream's <c>useTempDirs</c>).</summary>
public abstract class TempDirTests : IDisposable
{
    private readonly List<string> _dirs = [];

    public void Dispose()
    {
        foreach (var dir in _dirs)
        {
            if (Directory.Exists(dir))
            {
                GitRepo.RemoveRepo(dir);
            }
        }

        GC.SuppressFinalize(this);
    }

    /// <summary>A new empty directory, removed with the test (upstream's <c>tempDir()</c>).</summary>
    protected string TempDir()
    {
        var dir = Directory.CreateTempSubdirectory("e2e-since-last-run-test-").FullName;
        _dirs.Add(dir);
        return dir;
    }
}

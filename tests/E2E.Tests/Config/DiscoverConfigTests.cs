// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.Config;

public sealed class DiscoverConfigTests
{
    [Fact]
    public void Find_stops_at_the_repository_root()
    {
        var root = Path.Combine(Path.GetTempPath(), "e2e-discover", Guid.NewGuid().ToString("n"));
        var cwd = Path.Combine(root, "repo", "a", "b");
        Directory.CreateDirectory(cwd);
        try
        {
            File.WriteAllText(Path.Combine(root, E2EConfig.FileName), "{}");
            // A worktree or submodule has a .git file, not a directory.
            File.WriteAllText(Path.Combine(root, "repo", ".git"), "");

            Assert.Null(E2EConfig.Find(cwd));

            var inside = Path.Combine(root, "repo", E2EConfig.FileName);
            File.WriteAllText(inside, "{}");
            Assert.Equal(inside, E2EConfig.Find(cwd));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>Partial: the port has one config file name, so there is no second spelling.</summary>
    [Fact]
    public void Walks_up_from_cwd_to_the_nearest_config_and_roots_the_project_there()
    {
        var root = Path.Combine(Path.GetTempPath(), "e2e-discover", Guid.NewGuid().ToString("n"));
        var nested = Path.Combine(root, "repo", "apps", "web", "src");
        Directory.CreateDirectory(nested);
        try
        {
            File.WriteAllText(Path.Combine(root, "repo", ".git"), "");
            var outer = Path.Combine(root, "repo", E2EConfig.FileName);
            var inner = Path.Combine(root, "repo", "apps", "web", E2EConfig.FileName);
            File.WriteAllText(outer, "{}");
            File.WriteAllText(inner, "{}");

            Assert.Equal(inner, E2EConfig.Find(nested));
            Assert.Equal(Path.Combine(root, "repo", "apps", "web"), E2EConfig.Load(inner).ProjectRoot);
            Assert.Equal(outer, E2EConfig.Find(Path.Combine(root, "repo", "apps")));
            Assert.Equal(Path.Combine(root, "repo"), E2EConfig.Load(outer).ProjectRoot);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// Partial: upstream's <c>discoverConfig</c> also refuses two config spellings side by side, and the port has one file name. The port's
    /// <c>E2EConfig.Load</c> reports a missing explicit path as <c>INVALID_CONFIG</c>; the <c>CONFIG_NOT_FOUND</c> messages are checked on
    /// <c>ExplicitConfigNotFound</c>, which the MCP server and <c>e2e explore</c> raise.
    /// </summary>
    [Fact]
    public void Partial_Refuses_two_spellings_side_by_side_and_an_explicit_path_that_does_not_exist()
    {
        var root = Path.Combine(Path.GetTempPath(), "e2e-discover", Guid.NewGuid().ToString("n"));
        var custom = Path.Combine(root, "custom");
        var typed = Path.Combine("custom", "my.config.json");
        var nested = Path.Combine(custom, typed);
        var relative = E2EConfig.ExplicitConfigNotFound(custom, typed, nested);
        Assert.Equal("CONFIG_NOT_FOUND", relative.Code);
        Assert.Equal(
            "config file not found: "
                + nested
                + " ("
                + typed
                + " resolved against the working directory "
                + custom
                + "); pass an absolute path, or a path relative to that directory",
            relative.Message
        );
        var absolute = E2EConfig.ExplicitConfigNotFound(
            root,
            Path.Combine(root, "missing.config.json"),
            Path.Combine(root, "missing.config.json")
        );
        Assert.Equal("CONFIG_NOT_FOUND", absolute.Code);
        Assert.Equal("config file not found: " + Path.Combine(root, "missing.config.json"), absolute.Message);

        var missing = Path.Combine(
            Path.GetTempPath(),
            "e2e-discover",
            Guid.NewGuid().ToString("n"),
            "missing.config.json"
        );

        var error = Assert.Throws<ConfigurationException>(() => E2EConfig.Load(missing));

        Assert.Equal("INVALID_CONFIG", error.Code);
        Assert.Contains("Cannot read " + missing, error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Partial: the <c>missingConfigError</c> cases of upstream's <c>discoverConfig</c> block; the port's one config file is
    /// <c>e2e.config.json</c>, so the lookalike is a script file.
    /// </summary>
    [Fact]
    public void Partial_Suggests_a_nested_config_or_the_replacement_for_a_lookalike()
    {
        InTree(["e2e.config.ts"], root =>
        {
            var error = E2EConfig.MissingConfigError(root);
            Assert.Equal("CONFIG_NOT_FOUND", error.Code);
            Assert.Contains(
                "found e2e.config.ts, but only e2e.config.json is loaded: replace it with e2e.config.json",
                error.Message,
                StringComparison.Ordinal
            );
        });
        InTree(["apps/web/e2e.config.json"], root =>
        {
            Assert.Contains(
                "found apps/web/e2e.config.json: run from apps/web, or pass --config apps/web/e2e.config.json",
                E2EConfig.MissingConfigError(root).Message,
                StringComparison.Ordinal
            );
            Assert.Contains(
                "found apps/web/e2e.config.json: pick it",
                E2EConfig.MissingConfigError(root, "unused", _ => "pick it").Message,
                StringComparison.Ordinal
            );
        });
        InTree(["apps/client(web)/e2e.config.json"], root =>
        {
            var quote = OperatingSystem.IsWindows() ? "\"" : "'";
            Assert.Contains(
                $"run from {quote}apps/client(web){quote}, or pass --config {quote}apps/client(web)/e2e.config.json{quote}",
                E2EConfig.MissingConfigError(root).Message,
                StringComparison.Ordinal
            );
        });
    }

    private static void InTree(string[] files, Action<string> check)
    {
        var root = Path.Combine(Path.GetTempPath(), "e2e-discover", Guid.NewGuid().ToString("n"));
        try
        {
            foreach (var file in files)
            {
                var path = Path.Combine(root, file);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, "");
            }

            check(root);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}

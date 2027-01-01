// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using BundledSkill = E2E.Cli.Skill;

namespace E2E.Cli.Tests.Skill;

public sealed class TheBundledAgentSkillTests
{
    [Fact]
    public void Starts_with_a_SKILL_md_whose_frontmatter_names_the_skill_after_its_directory()
    {
        var files = BundledSkill.ReadFiles();
        var skill = files[0];
        Assert.Equal("SKILL.md", skill.Relative);
        Assert.Matches(new Regex("^---\r?\nname: e2e-dotnet\r?\ndescription: .+\r?\n---\r?\n"), skill.Content);
        Assert.Equal(
            BundledSkill.Topics().Select(topic => "references/" + topic + ".md"),
            files.Skip(1).Select(file => file.Relative)
        );
        var description = Regex.Match(skill.Content, "^description: (.+?)\r?$", RegexOptions.Multiline).Groups[1].Value;
        Assert.InRange(description.Length, 1, 1024);
        Assert.DoesNotContain(": ", description, StringComparison.Ordinal);
    }

    [Fact]
    // The pinned list is the files the port's skill shipped when it gained the list; upstream's nine files of 0.25 are its own.
    public void Lists_every_file_it_ships_among_the_files_the_skill_has_ever_shipped_which_init_may_remove_once_retired()
    {
        Assert.All(BundledSkill.ReadFiles(), file => Assert.Contains(file.Relative, BundledSkill.ShippedSkillFiles));
        string[] shippedSoFar =
        [
            "SKILL.md",
            "references/agent.md",
            "references/bug-bash.md",
            "references/debugging.md",
            "references/explore.md",
            "references/host.md",
            "references/macos.md",
            "references/mcp.md",
            "references/mobile.md",
            "references/running.md",
            "references/setup.md",
            "references/windows.md",
            "references/writing-tests-nunit.md",
            "references/writing-tests-tunit.md",
            "references/writing-tests-xunit.md",
            "references/writing-tests.md",
        ];
        Assert.All(shippedSoFar, file => Assert.Contains(file, BundledSkill.ShippedSkillFiles));
        Assert.Equal(BundledSkill.ShippedSkillFiles.Count, BundledSkill.ShippedSkillFiles.Distinct().Count());
    }

    [Fact]
    // The port adds one writing-tests topic per test framework (NUnit, TUnit, xUnit v3) to upstream's eight.
    public void Offers_one_topic_per_reference_file_and_lists_every_topic_in_SKILL_md()
    {
        var topics = BundledSkill.Topics();
        Assert.Equal(
            [
                "agent",
                "bug-bash",
                "debugging",
                "explore",
                "host",
                "macos",
                "mcp",
                "mobile",
                "running",
                "setup",
                "windows",
                "writing-tests",
                "writing-tests-nunit",
                "writing-tests-tunit",
                "writing-tests-xunit",
            ],
            topics
        );
        var overview = BundledSkill.ReadGuide(null) ?? "";
        var linked = Regex
            .Matches(overview, @"\[references/([a-z-]+)\.md\]\(references/\1\.md\)")
            .Select(match => match.Groups[1].Value)
            .Order(StringComparer.Ordinal);
        Assert.Equal(topics, linked);
        foreach (var topic in topics)
        {
            Assert.Contains("| `" + topic + "` |", overview, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Opens_every_reference_longer_than_100_lines_with_a_Contents_list_of_its_sections()
    {
        // Agents sometimes read only the head of a long file; the list shows them what the rest holds.
        foreach (
            var file in BundledSkill
                .ReadFiles()
                .Where(skillFile => skillFile.Relative.StartsWith("references/", StringComparison.Ordinal))
        )
        {
            if (file.Content.Split('\n').Length <= 100)
            {
                continue;
            }

            var sections = SectionHeadings(file.Content);
            Assert.True(sections.Count > 0 && sections[0] == "Contents", file.Relative);
            var listed = Regex.Match(file.Content, @"\n## Contents\r?\n\r?\n((?:- .*\r?\n)+)").Groups[1].Value;
            Assert.True(
                listed
                    .TrimEnd()
                    .Split('\n')
                    .Select(line => line.TrimEnd('\r')["- ".Length..])
                    .SequenceEqual(sections.Skip(1)),
                file.Relative
            );
        }
    }

    [Fact]
    // Upstream's overview names `npx e2e guide <topic>`; the .NET tool is `e2e` itself.
    public void Prints_the_overview_without_its_frontmatter_and_each_topic_verbatim()
    {
        var overview = BundledSkill.ReadGuide(null) ?? "";
        Assert.StartsWith("# e2e", overview, StringComparison.Ordinal);
        Assert.DoesNotContain("\n---\n", overview, StringComparison.Ordinal);
        Assert.Contains("e2e guide <topic>", overview, StringComparison.Ordinal);
        foreach (var topic in BundledSkill.Topics())
        {
            var text = BundledSkill.ReadGuide(topic) ?? "";
            Assert.StartsWith("# ", text, StringComparison.Ordinal);
            Assert.Equal(
                BundledSkill.ReadFiles().Single(file => file.Relative == "references/" + topic + ".md").Content,
                text
            );
        }

        Assert.Null(BundledSkill.ReadGuide("nope"));
        Assert.Null(BundledSkill.ReadGuide("../SKILL"));
    }

    [Fact]
    public void Runs_the_installed_CLI_as_npx_e2e_without_no_install_or_the_scoped_package_name()
    {
        foreach (var file in BundledSkill.ReadFiles())
        {
            AssertUsesOnlyTheInstalledCli(file.Relative, file.Content);
        }

        foreach (var skillDirectory in Directory.EnumerateDirectories(Path.Combine(RepoRoot(), "skills")))
        {
            var path = Path.Combine(skillDirectory, "SKILL.md");
            Assert.True(File.Exists(path), path);
            AssertUsesOnlyTheInstalledCli(path, File.ReadAllText(path));
        }
    }

    /// <summary>Each skill file must use only the installed CLI: no <c>--no-install</c>, no bare <c>npx</c>/<c>bunx</c> e2e, and no scoped package name.</summary>
    private static void AssertUsesOnlyTheInstalledCli(string relative, string content)
    {
        Assert.False(content.Contains("--no-install", StringComparison.Ordinal), relative);
        Assert.False(Regex.IsMatch(content, @"\b(?:npx|bunx)\s+(?:-(?!-no-install\b)\S*\s+)*e2e\b"), relative);
        Assert.False(content.Contains("@e2edev/e2e", StringComparison.Ordinal), relative);
    }

    /// <summary>The repo root, found above the test output by the <c>E2E.slnx</c> file.</summary>
    private static string RepoRoot()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root.FullName, "E2E.slnx")))
        {
            root = root.Parent ?? throw new InvalidOperationException("no E2E.slnx above " + AppContext.BaseDirectory);
        }

        return root.FullName;
    }

    /// <summary>The <c>## </c> headings of a markdown file, in order, skipping fenced code blocks.</summary>
    private static List<string> SectionHeadings(string markdown)
    {
        var headings = new List<string>();
        var fenced = false;
        foreach (var line in markdown.Split('\n'))
        {
            if (line.StartsWith("```", StringComparison.Ordinal))
            {
                fenced = !fenced;
            }

            if (!fenced && line.StartsWith("## ", StringComparison.Ordinal))
            {
                headings.Add(line["## ".Length..].Trim());
            }
        }

        return headings;
    }
}

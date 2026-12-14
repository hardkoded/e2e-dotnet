// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using E2E.Tests.DomConformance;

namespace E2E.Tests.Goldens;

/// <summary>
/// The files <c>goldens.test.ts</c> reads and writes, and the switches it reads. <c>goldens/&lt;page&gt;.json</c> is the reference
/// intake's semantics of a page, the raw nodes its reader answered and the tree its projection built. <c>expected/&lt;intake&gt;.txt</c>
/// lists how another intake's semantics differ from the reference's, one difference per line with the reason it is there.
/// <c>boxes/&lt;platform&gt;/&lt;intake&gt;.json</c> is every box an intake read, compared only on the platform it was written on (see
/// <see cref="Normalize"/>). <c>expected/&lt;intake&gt;.locators.txt</c> lists the locator queries from <see cref="Queries"/> where another
/// intake returns different nodes or order than the reference. <c>E2E_DOM_GOLDENS_UPDATE=1</c> rewrites all four from the run; a new line of an
/// expected file is marked <c>TODO</c> and fails until someone writes its reason. <c>E2E_DOM_INTAKES=web,electron</c> runs only the intakes
/// named, and the reference always; a name that is no intake fails. A test of an intake not named returns at once, as xUnit 2 cannot skip
/// at run time. Of the boxes files only
/// <c>boxes/linux/web.json</c> is committed (#3456): on Linux an intake reads under <c>fonts.conf</c> beside them, which resolves
/// every family to DejaVu, so the file is the same here and in CI; upstream commits its <c>boxes/darwin/</c> files instead.
/// </summary>
public static class GoldenFiles
{
    public const string Hint = "rerun with E2E_DOM_GOLDENS_UPDATE=1 and review the diff";

    public static readonly bool Update = Environment.GetEnvironmentVariable("E2E_DOM_GOLDENS_UPDATE") == "1";

    /// <summary>The names in <c>E2E_DOM_INTAKES</c>, or <see langword="null"/> when it is not set.</summary>
    public static IReadOnlyList<string>? Selected { get; } =
        Environment.GetEnvironmentVariable("E2E_DOM_INTAKES")?.Split(',');

    /// <summary>Fails when <c>E2E_DOM_INTAKES</c> names no intake: a misspelt name would run the reference alone and pass having compared nothing.</summary>
    public static void CheckSelected()
    {
        var unknown = Selected?.Where(name => !Intakes.All.Any(intake => intake.Name == name)).ToList() ?? [];
        if (unknown.Count > 0)
        {
            throw new InvalidOperationException(
                $"E2E_DOM_INTAKES names no intake: {string.Join(", ", unknown)}. The intakes are {string.Join(", ", Intakes.All.Select(intake => intake.Name))}."
            );
        }
    }

    /// <summary>Whether the tests of <paramref name="intake"/> run: the reference always, the others when <c>E2E_DOM_INTAKES</c> is unset or names them.</summary>
    public static bool IsSelected(IIntake intake) =>
        intake == Intakes.Reference || Selected is null || Selected.Contains(intake.Name);

    /// <summary>The platform directory of the boxes: Node's <c>process.platform</c> names (<c>darwin</c>, <c>linux</c>, <c>win32</c>).</summary>
    public static string Platform =>
        OperatingSystem.IsMacOS() ? "darwin"
        : OperatingSystem.IsWindows() ? "win32"
        : "linux";

    /// <summary>The data files sit in the source tree, found by the solution file beside <c>tests/</c>: the tests run from the build output.</summary>
    public static string Root
    {
        get
        {
            for (
                var directory = new DirectoryInfo(AppContext.BaseDirectory);
                directory is not null;
                directory = directory.Parent
            )
            {
                if (File.Exists(Path.Combine(directory.FullName, "E2E.slnx")))
                {
                    return Path.Combine(directory.FullName, "tests", "E2E.Tests", "DomConformance");
                }
            }

            throw new InvalidOperationException("E2E.slnx not found above the test output.");
        }
    }

    public static string Slug(string name) =>
        System.Text.RegularExpressions.Regex.Replace(name.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');

    public static string GoldenFile(string page) => Path.Combine(Root, "goldens", $"{Slug(page)}.json");

    public static string BoxesFile(string intake) => Path.Combine(Root, "boxes", Platform, $"{intake}.json");

    public static string ExpectedFile(string intake) => Path.Combine(Root, "expected", $"{intake}.txt");

    public static string LocatorsFile(string intake) => Path.Combine(Root, "expected", $"{intake}.locators.txt");

    public static void Write(string file, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text, new UTF8Encoding(false));
    }

    /// <summary>The text of a committed file, with the line ends of the repository's own.</summary>
    public static string Read(string file) =>
        File.Exists(file) ? File.ReadAllText(file).Replace("\r\n", "\n", StringComparison.Ordinal) : "";

    /// <summary>One difference as a line of an expected file, without its reason (upstream's <c>keyOf</c>).</summary>
    public static string KeyOf(string page, string intake, Difference difference, int count) =>
        string.Join(
                " | ",
                page,
                $"{difference.Scope} {difference.Field}",
                count == 1 ? difference.Node : $"{difference.Node} ({count} nodes)",
                $"under {difference.Under}",
                $"{Intakes.Reference.Name} {difference.Reference}",
                $"{intake} {difference.Other}"
            )
            .Replace("\n", " ", StringComparison.Ordinal);

    /// <summary>Fails if <paramref name="file"/> has stale entries or misses differences seen in this run, or rewrites it when updating (upstream's <c>checkExpected</c>).</summary>
    public static void CheckExpected(string file, string header, IReadOnlySet<string> seen, IReadOnlySet<string> pages)
    {
        var expected = File.Exists(file)
            ? E2E.Tests.Crosscheck.CrosscheckExpectations.ReadExpectations(file)
            : new Dictionary<string, string>(StringComparer.Ordinal);
        // A page taken out of the fixtures never runs, so its lines would never go stale.
        var orphaned = expected
            .Keys.Where(key =>
                !DomConformanceFixtures.Pages.Any(page => key.StartsWith($"{page.Name} | ", StringComparison.Ordinal))
            )
            .ToList();
        if (Update)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            E2E.Tests.Crosscheck.CrosscheckExpectations.WriteExpectations(
                file,
                header,
                expected
                    .Where(entry => !orphaned.Contains(entry.Key))
                    .ToDictionary(entry => entry.Key, entry => entry.Value),
                seen,
                pages
            );
            return;
        }

        var (unexpected, stale) = E2E.Tests.Crosscheck.CrosscheckExpectations.DiffExpectations(expected, seen, pages);
        var todo = expected
            .Where(entry => entry.Value == E2E.Tests.Crosscheck.CrosscheckExpectations.TodoReason)
            .Select(entry => entry.Key)
            .ToList();
        Assert.True(
            unexpected.Count == 0 && stale.Count == 0 && orphaned.Count == 0 && todo.Count == 0,
            $"{Hint} of {Path.GetRelativePath(Root, file)}\nunexpected:\n{string.Join('\n', unexpected)}\nstale:\n{string.Join('\n', stale)}\norphaned:\n{string.Join('\n', orphaned)}\ntodo:\n{string.Join('\n', todo)}"
        );
    }
}

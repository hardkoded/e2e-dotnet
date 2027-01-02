// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;

namespace E2E;

/// <summary>Whether a collected test is an ordinary test or a setup test that saves a session (upstream's <c>kind: 'test' | 'setup'</c>, <c>collect/collect.ts</c>).</summary>
public enum TestKind
{
    /// <summary>An ordinary test.</summary>
    Test,

    /// <summary>A test that saves a session for others.</summary>
    Setup,
}

/// <summary>How a test was declared (upstream's <c>TestMode</c>, <c>collect/registry.ts</c>): plainly, skipped, or skipped as <c>fixme</c>. Focus is separate (<see cref="CollectedTest.Focused"/>).</summary>
internal enum TestMode
{
    Normal,
    Skip,
    Fixme,
}

/// <summary>
/// A <c>describe</c> group (upstream's <c>GroupNode</c>, <c>collect/registry.ts</c>, which also holds the group's options). The selection reads its title to name a serial group.
/// A group is its own identity, as in upstream: two groups with one title are two scopes.
/// </summary>
internal sealed class GroupNode(string title)
{
    /// <summary>The group's title.</summary>
    public string Title { get; } = title;

    /// <summary>The group around it, when it is nested.</summary>
    public GroupNode? Parent { get; init; }

    /// <summary>Whether the group is <c>describe.serial</c>: its tests run in order on one shared session (upstream's <c>serial</c>).</summary>
    public bool Serial { get; init; }
}

/// <summary>
/// A test as collection names it (upstream's <c>CollectedTest</c>, <c>collect/collect.ts</c>, with its <c>TestIdentity</c> and
/// <c>RegisteredTest</c>): the identity a report carries, and what selection reads. Not ported: the test body, hooks and fixtures,
/// and the raw <c>options</c> with the <c>group</c> chain they resolve through.
/// </summary>
internal sealed record CollectedTest
{
    public required TestKind Kind { get; init; }

    public required string Title { get; init; }

    /// <summary>The describe titles, then the test title.</summary>
    public required IReadOnlyList<string> TitlePath { get; init; }

    public required int DeclarationIndex { get; init; }

    /// <summary>The sessions a setup test saves.</summary>
    public IReadOnlyList<string> Sessions { get; init; } = [];

    /// <summary>The tags with registered secrets masked, outermost describe first, each once.</summary>
    public IReadOnlyList<string> Tags { get; init; } = [];

    /// <summary>Whether the test declares a tag as written; null when masking changed none. What <c>--tag</c> selects on.</summary>
    public Func<string, bool>? MatchesOriginalTag { get; init; }

    /// <summary>Normalized project-root-relative file path with <c>/</c> separators.</summary>
    public required string File { get; init; }

    /// <summary>Where the test is declared, as recorded; null when nothing was.</summary>
    public SourceLocation? Source { get; init; }

    public required string Id { get; init; }

    /// <summary>
    /// The targets that take the test, which its framework fixtures name (upstream's <c>targets</c> of a collected file, which each target's
    /// <c>tests</c> globs name); null when every target does.
    /// </summary>
    public IReadOnlyList<string>? FixtureTargets { get; init; }

    /// <summary>
    /// Whether a framework run of several targets could not tell which one the test's fixture names, so it has a pair on each and none of them
    /// says it runs there. .NET-only.
    /// </summary>
    public bool TargetUnknown { get; init; }

    public string? SerialId { get; init; }

    public TestMode Mode { get; init; } = TestMode.Normal;

    /// <summary>Whether <c>.only</c> focuses this test (upstream's <c>focused</c>); a focused test in the run filters every unfocused one. A skipped test stays focused.</summary>
    public bool Focused { get; init; }

    /// <summary>Outermost serial group, when the test is a serial-group member.</summary>
    public GroupNode? SerialRoot { get; init; }

    /// <summary>Whether the positionals selected this test (always, with none); an unselected setup test still runs when a selected test consumes its session.</summary>
    public bool Selected { get; init; } = true;

    /// <summary>Whether the test shares its unnamed screenshot title with another test of the same dashed stem (upstream's <c>screenshotTitleShared</c>, <c>collect/collect.ts</c>).</summary>
    public required bool ScreenshotTitleShared { get; init; }

    /// <summary>
    /// The test's options once resolved (upstream's <c>resolveOptions(test, config)</c>, which the port does not have yet: no group chain and
    /// no resolved config). .NET-only: a collected test carries its result.
    /// </summary>
    public required ResolvedTestOptions Options { get; init; }
}

/// <summary>A collected file, with what the selection reads of it (upstream's <c>CollectedFile</c>, <c>collect/collect.ts</c>).</summary>
internal sealed record CollectedFile
{
    public required string File { get; init; }

    /// <summary>Whether the positionals selected this file; a test in it is selected too unless <c>Lines</c> leaves it out.</summary>
    public bool Selected { get; init; } = true;

    /// <summary>The declaration lines <c>file:line</c> positionals named; only the tests declared at those lines are selected. Null when the file was selected whole.</summary>
    public IReadOnlyList<int>? Lines { get; init; }

    /// <summary>With <see cref="Lines"/>, the lines at which this file itself declares tests, for the <c>NO_TESTS</c> message.</summary>
    public IReadOnlyList<int>? DeclaredLines { get; init; }
}

/// <summary>A discovered file a narrowed run could not collect, and why (upstream's <c>UncollectedFile</c>).</summary>
internal sealed record UncollectedFile(string File, string Reason);

/// <summary>
/// What collection found (upstream's <c>Collection</c>). Not ported: <c>nearMisses</c> and <c>unmatchedPositionals</c>, which only the
/// glob and positional diagnostics of <c>NO_TESTS</c> read, and each file's <c>registration</c> and <c>tests</c>.
/// </summary>
internal sealed record Collection
{
    public IReadOnlyList<CollectedFile> Files { get; init; } = [];

    public IReadOnlyList<CollectedTest> Tests { get; init; } = [];

    /// <summary>Files positionals left unselected that failed to collect.</summary>
    public IReadOnlyList<UncollectedFile> Uncollected { get; init; } = [];
}

// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Tests.DomConformance;

namespace E2E.Tests.Goldens;

/// <summary>Ported from upstream's <c>goldens.test.ts</c> (<c>apps/dom-conformance</c>): the tests outside any <c>describe</c>.</summary>
public sealed class GoldensTests
{
    [Fact]
    public void Keeps_a_golden_file_for_a_fixture_page_only()
    {
        var directory = Path.Combine(GoldenFiles.Root, "goldens");
        var files = Directory.Exists(directory) ? Directory.GetFiles(directory).Select(Path.GetFileName).ToList() : [];
        var wanted = DomConformanceFixtures
            .Pages.Select(page => $"{GoldenFiles.Slug(page.Name)}.json")
            .ToHashSet(StringComparer.Ordinal);
        Assert.True(
            files.All(file => wanted.Contains(file!)),
            $"delete the golden files of pages the fixtures no longer hold: {string.Join(", ", files.Where(file => !wanted.Contains(file!)))}"
        );
    }
}

// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.ReadSemanticsFunction;

/// <summary>
/// Port-only: the shared reader's strict role-query names (<c>ariaRead</c> of upstream's <c>markRoleRead</c> in
/// <c>in-page/read-semantics.ts</c>, e2e-inc/e2e#3184 and #3272). The web engine resolves role queries through Playwright, whose role
/// selector applies these exclusions itself, so no upstream <c>it</c> reaches this field in the port; the tree engines read it from here.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class StrictRoleNameReaderTests(ChromiumPage chromium) : IClassFixture<ChromiumPage>
{
    [Fact]
    public async Task Marks_the_strict_role_name_of_name_prohibited_roles_aria_placeholder_and_editor_placeholders()
    {
        await chromium.Page.SetContentAsync(
            """
            <p title="Help" data-testid="para">Plain copy</p>
            <p role="none" aria-label="Lead" data-testid="role-none">None role</p>
            <div role="generic" aria-label="G" data-testid="role-generic">Box</div>
            <time aria-label="AL" data-testid="time-el">2026-12-17</time>
            <dfn aria-label="T" data-testid="term-el">Term</dfn>
            <mark aria-label="M" data-testid="mark-el">Mark</mark>
            <dl><dd aria-label="D" data-testid="def-el">Def</dd></dl>
            <textarea aria-placeholder="Details" data-testid="ta"></textarea>
            <div contenteditable="true" role="textbox" aria-placeholder="Hello" data-placeholder="World" data-testid="ed-both"></div>
            <div contenteditable="true" role="textbox" data-placeholder="OnlyEditor" data-testid="ed-only"></div>
            <button data-testid="plain-button">Go</button>
            """
        );
        var (nodes, _) = await chromium.CaptureAllAsync();
        var byTestId = nodes.Where(node => node.TestId is not null).ToDictionary(node => node.TestId!);
        foreach (
            var id in new[]
            {
                "para",
                "role-generic",
                "time-el",
                "term-el",
                "mark-el",
                "def-el",
                "ta",
                "ed-both",
                "ed-only",
            }
        )
        {
            // The name a role query reads: the node's own, which a locator read already takes strictly, unless AriaRead says otherwise.
            var node = byTestId[id];
            Assert.Null(node.AriaRead is null ? node.Name : node.AriaRead.Name);
        }

        // A role "none" has no prohibited-name exclusion of its own: Playwright names it by its label.
        Assert.Equal("Lead", byTestId["role-none"].AriaRead?.Name ?? byTestId["role-none"].Name);
        Assert.Null(byTestId["plain-button"].AriaRead);
    }
}

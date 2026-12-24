// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.ReadNodeRoles;

/// <summary>
/// Upstream's <c>describe('HTML-AAM implicit roles in Chromium role queries')</c> (<c>packages/web/tests/integration/read-node-roles.test.ts</c>)
/// holds the two <c>it</c>s e2e-inc/e2e#3272 adds and the one of e2e-inc/e2e#3958. The describe's other <c>it</c>s come from e2e-inc/e2e#3184, the direct-CDP Chromium
/// role-query reader the port replaces with Playwright's role selector (COMPATIBILITY.md, "Not ported"), and are not ported: one of them
/// expects Playwright's <c>&lt;s&gt;</c> role to differ and another exercises the direct-CDP 50,000 candidate limit. The <c>it</c>
/// e2e-inc/e2e#3958 adds is <c>Partial_</c>.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class HtmlAamImplicitRolesInChromiumRoleQueriesTests
{
    [Fact]
    public async Task Partial_Keeps_unnamed_forms_out_of_raw_role_queries_when_named_controls_shadow_ariaLabelledByElements()
    {
        using var site = await TinySite.StartAsync(
            Page(
                """
                <form data-testid="shadowed"><input name="ariaLabelledByElements"><input name="ariaLabelledByElements"></form>
                <form data-testid="control"><input name="normal"><input name="normal"></form>
                <form data-testid="named" aria-label="Named"><input></form>
                <span id="billing-label">Billing details</span>
                <form data-testid="billing" aria-labelledby="billing-label">
                  <input name="ariaLabelledByElements"><input name="ariaLabelledByElements">
                </form>
                """
            )
        );
        await using var engine = await WebSemanticsTests.OpenAsync(site.Url, new WebEngineOptions { Headless = true });
        async Task<string[]> LocateIdsAsync(string selector) =>
            [
                .. (
                    await engine.LocateAsync(
                        WebLocators.SelectorNode(selector),
                        TimeSpan.FromSeconds(5),
                        CancellationToken.None
                    )
                ).Select(node => node.TestId!),
            ];
        Assert.Equal(["named", "billing"], await LocateIdsAsync("role=form"));
        // Upstream also reads role=form[name="Billing details"] as ["billing"]. Playwright's own role selector computes the name
        // through form.ariaLabelledByElements, which the two inputs of that name shadow, and answers [].
    }

    [Fact]
    public async Task Checks_mixed_state_by_effective_role_on_role_overridden_inputs_and_indeterminate_radios()
    {
        using var site = await TinySite.StartAsync(
            Page(
                """
                <input id="btn-mixed" type="checkbox" role="button" aria-pressed="mixed" data-testid="btn-mixed">
                <input id="btn-pressed" type="checkbox" role="button" aria-pressed="true" data-testid="btn-pressed">
                <input id="ind-radio" type="radio" checked data-testid="ind-radio">
                <script>
                  document.getElementById('btn-pressed').indeterminate = true;
                  document.getElementById('ind-radio').indeterminate = true;
                </script>
                """
            )
        );
        var session = await WebSemanticsTests.StartSessionAsync(site.Url);
        await WebSemanticsTests.RunAsync(session, async () =>
        {
            await session.Screen.NavigateAsync("/");
            var pressedTrue = await TestIdsAsync(
                session.Screen.GetByRole("button", new RoleOptions { Pressed = true })
            );
            var pressedFalse = await TestIdsAsync(
                session.Screen.GetByRole("button", new RoleOptions { Pressed = false })
            );
            var radioTrue = await TestIdsAsync(session.Screen.GetByRole("radio", new RoleOptions { Checked = true }));
            var radioFalse = await TestIdsAsync(session.Screen.GetByRole("radio", new RoleOptions { Checked = false }));
            Assert.Equal(["btn-pressed"], pressedTrue);
            Assert.Equal([], pressedFalse);
            Assert.Equal([], radioTrue);
            Assert.Equal([], radioFalse);
        });
    }

    [Fact]
    public async Task Excludes_name_prohibited_titles_time_term_mark_definition_generic_labels_aria_placeholder_and_editor_placeholders_from_strict_getByRole_names()
    {
        using var site = await TinySite.StartAsync(
            Page(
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
                """
            )
        );
        var session = await WebSemanticsTests.StartSessionAsync(site.Url);
        await WebSemanticsTests.RunAsync(session, async () =>
        {
            await session.Screen.NavigateAsync("/");
            async Task<List<string?>> LocateIds(string role, string name) =>
                await TestIdsAsync(session.Screen.GetByRole(role, name, exact: true));
            Assert.Equal([], await LocateIds("paragraph", "Help"));
            Assert.Equal(["para"], await LocateIds("paragraph", ""));
            Assert.Equal(["role-none"], await LocateIds("none", "Lead"));
            Assert.Equal([], await LocateIds("generic", "G"));
            Assert.Equal([], await LocateIds("time", "AL"));
            Assert.Equal([], await LocateIds("term", "T"));
            Assert.Equal([], await LocateIds("mark", "M"));
            Assert.Equal([], await LocateIds("definition", "D"));
            Assert.Equal([], await LocateIds("textbox", "Details"));
            Assert.Equal([], await LocateIds("textbox", "Hello"));
            Assert.Equal([], await LocateIds("textbox", "World"));
            Assert.Equal([], await LocateIds("textbox", "OnlyEditor"));
            Assert.Equal(["ta", "ed-both", "ed-only"], await LocateIds("textbox", ""));
        });
    }

    [Fact]
    public async Task Reads_an_image_map_area_link_and_a_datalist_by_their_implicit_roles_on_the_located_node_which_toHaveRole_compares()
    {
        using var site = await TinySite.StartAsync(
            Page(
                """
                <img usemap="#plan" alt="Floor plan" width="20" height="10" src="data:image/gif;base64,R0lGODlhAQABAAAAACw=">
                <map name="plan"><area shape="rect" coords="0,0,10,10" href="#room" alt="Room 1" data-testid="area"></map>
                <input list="cities" aria-label="City"><datalist id="cities" data-testid="datalist"><option value="Paris"></option></datalist>
                """
            )
        );
        await using var engine = await WebSemanticsTests.OpenAsync(site.Url, new WebEngineOptions { Headless = true });
        async Task<string?> RoleOfAsync(string testId) =>
            (
                await engine.LocateAsync(
                    new LocatorExpression { Kind = "testid", Value = testId },
                    TimeSpan.FromSeconds(5),
                    CancellationToken.None
                )
            )[0].Role;
        Assert.Equal("link", await RoleOfAsync("area"));
        Assert.Equal("listbox", await RoleOfAsync("datalist"));
    }

    [Fact]
    public async Task Names_an_image_map_area_link_by_its_alt_text_before_its_title()
    {
        using var site = await TinySite.StartAsync(
            Page(
                """
                <style>area { display: inline-block }</style>
                <img usemap="#chart" alt="Balances" width="20" height="10" src="data:image/gif;base64,R0lGODlhAQABAAAAACw=">
                <map name="chart"><area shape="rect" coords="0,0,10,10" href="#savings" alt="Savings" title="View transactions" data-testid="area"></map>
                """
            )
        );
        await using var engine = await WebSemanticsTests.OpenAsync(site.Url, new WebEngineOptions { Headless = true });
        async Task<List<string?>> LocateIdsAsync(string name) =>
            (
                await engine.LocateAsync(
                    LocatorExpression.ForRole("link", TextMatch.FromString(name), new RoleOptions()),
                    TimeSpan.FromSeconds(5),
                    CancellationToken.None
                )
            )
                .Select(node => node.TestId)
                .ToList();
        Assert.Equal(["area"], await LocateIdsAsync("Savings"));
        Assert.Empty(await LocateIdsAsync("View transactions"));
    }

    private static string Page(string body) => $"<!DOCTYPE html><html><body>{body}</body></html>";

    private static async Task<List<string?>> TestIdsAsync(Locator locator)
    {
        var testIds = new List<string?>();
        foreach (var match in await locator.AllAsync())
        {
            testIds.Add(await match.GetAttributeAsync("data-testid"));
        }

        return testIds;
    }
}

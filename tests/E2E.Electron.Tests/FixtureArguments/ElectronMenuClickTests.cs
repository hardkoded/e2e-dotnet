// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;

namespace E2E.Electron.Tests.FixtureArguments;

/// <summary>
/// Ported, as far as it has a .NET counterpart, from <c>describe('context.menu.click(path)')</c> in upstream's
/// <c>packages/electron/tests/unit/fixture-arguments.test.ts</c>. Upstream's fake surface records the calls a valid path makes;
/// the port's surface is sealed and reached only through a running app, so the valid dispatch is proven by the testbed's menu
/// suite instead, and what is checked here is the refusal before any read. The sibling <c>context.keyboard.press({ native })</c>
/// checks of that file port to nothing here: a non-boolean <c>native</c> cannot be passed to a <c>bool</c> parameter, and the
/// dispatch it records is the same surface the testbed suite reaches.
/// </summary>
public sealed class ElectronMenuClickTests
{
    private static async Task<TestException> RefusedAsync(IReadOnlyList<TextMatch>? path)
    {
        var menu = new ElectronMenu(null!);
        return await Assert.ThrowsAsync<TestException>(() => menu.ClickAsync(path!));
    }

    [Fact]
    public async Task Partial_Takes_a_non_empty_path_of_strings_and_regular_expressions_and_refuses_any_other_before_it_reads_the_menu()
    {
        foreach (var path in new IReadOnlyList<TextMatch>?[] { [], null, [null!], ["File", null!] })
        {
            var refused = await RefusedAsync(path);
            Assert.Equal("INVALID_ARGUMENT", refused.Code);
            Assert.Contains("the item's path", refused.Message, StringComparison.Ordinal);
        }

        // A path of strings and regular expressions passes the check and reaches the surface, which answers
        // for the machine it is on (no driver off macOS, no running app anywhere) rather than refusing the path.
        var surface = new ElectronSurface(ElectronOptionsResolver.Resolve(null));
        var electron = new Electron(surface, () => null, TimeSpan.FromSeconds(5));
        var reached = await Assert.ThrowsAnyAsync<E2EException>(() =>
            electron.Menu.ClickAsync(["File", new Regex("^Save")])
        );
        Assert.NotEqual("INVALID_ARGUMENT", reached.Code);
    }
}

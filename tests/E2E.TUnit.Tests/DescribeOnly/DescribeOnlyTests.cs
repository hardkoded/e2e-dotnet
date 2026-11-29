// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.TUnit.Tests.DescribeOnly;

/// <summary>Upstream's <c>test('outside', ...)</c> at the top of <c>describe-only.test.ts</c>'s file.</summary>
[Explicit]
public sealed class OutsideFixture : E2E.TUnit.E2ETest
{
    [Test]
    public void Outside() { }
}

/// <summary>Upstream's <c>describe.only('checkout', ...)</c>, with its nested <c>describe('refunds', ...)</c>.</summary>
[Explicit]
[Only]
public sealed class CheckoutFixture : E2E.TUnit.E2ETest
{
    [Test]
    public void Pays() { }

    [Explicit]
    public sealed class Refunds : E2E.TUnit.E2ETest
    {
        [Test]
        public void Refunds_a_card() { }
    }
}

/// <summary>Upstream's <c>describe('profile', { only: true }, ...)</c>.</summary>
[Explicit]
[Only]
public sealed class ProfileFixture : E2E.TUnit.E2ETest
{
    [Test]
    public void Renames() { }
}

/// <summary>Upstream's <c>describe('settings', ...)</c> with a <c>test.only</c> beside a plain test.</summary>
[Explicit]
public sealed class SettingsFixture : E2E.TUnit.E2ETest
{
    [Test]
    public void Sibling() { }

    [Test]
    [Only]
    public void Focused_elsewhere() { }
}

/// <summary>Upstream's CI case: a <c>describe.only</c> beside an unfocused test.</summary>
[Explicit]
[Only]
public sealed class CiCheckoutFixture : E2E.TUnit.E2ETest
{
    [Test]
    public void Pays() { }
}

/// <summary>
/// Upstream's <c>describe-only.test.ts</c>, <c>describe('describe.only')</c>. Both tests are partial: upstream runs a project with the <c>e2e</c> runner and checks the
/// report's passed results and the exit code (2 for <c>ONLY_IN_CI</c>), and the port has no runner to spawn, so these check discovery and <c>HostTestFilters.ExcludeAsync</c>.
/// </summary>
public sealed class DescribeOnlyTests
{
    private static readonly Type[] Focus =
    [
        typeof(OutsideFixture),
        typeof(CheckoutFixture),
        typeof(CheckoutFixture.Refunds),
        typeof(ProfileFixture),
        typeof(SettingsFixture),
    ];

    [Test]
    public async Task Partial_runs_the_focused_groups_and_a_test_only_beside_them_and_nothing_else()
    {
        var config = E2EConfig.Parse("{}", AppContext.BaseDirectory, _ => null);
        var discovered = E2E.TUnit.RunSelection.Discover(
            Focus,
            typeof(DescribeOnlyTests).Assembly,
            includeExplicit: true
        );

        var selection = await HostTestFilters.ExcludeAsync(
            config,
            [],
            null,
            discovered,
            _ => { },
            CancellationToken.None
        );

        var ran = discovered
            .Where(test => !selection.Excluded.ContainsKey(test.Key))
            .Select(test => $"{test.TypeName}.{test.Title}")
            .Order(StringComparer.Ordinal)
            .ToList();
        await Assert
            .That(ran)
            .IsEquivalentTo([
                "CheckoutFixture+Refunds.Refunds_a_card",
                "CheckoutFixture.Pays",
                "ProfileFixture.Renames",
                "SettingsFixture.Focused_elsewhere",
            ]);
        await Assert.That(selection.Excluded.Values.Distinct()).IsEquivalentTo(["not focused by .only"]);
        await Assert
            .That(selection.Excluded.Keys)
            .IsEquivalentTo([
                $"{typeof(OutsideFixture).FullName}.Outside",
                $"{typeof(SettingsFixture).FullName}.Sibling",
            ]);
    }

    [Test]
    public async Task Partial_is_refused_in_CI_with_ONLY_IN_CI()
    {
        var config = E2EConfig.Parse("{}", AppContext.BaseDirectory, name => name == "CI" ? "1" : null);
        var discovered = E2E.TUnit.RunSelection.Discover(
            [typeof(CiCheckoutFixture), typeof(OutsideFixture)],
            typeof(DescribeOnlyTests).Assembly,
            includeExplicit: true
        );

        var error = await Assert.ThrowsAsync<ConfigurationException>(async () =>
            await HostTestFilters.ExcludeAsync(config, [], null, discovered, _ => { }, CancellationToken.None)
        );

        await Assert.That(error!.Code).IsEqualTo("ONLY_IN_CI");
    }
}

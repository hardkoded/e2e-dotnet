// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.NUnit.Tests.DescribeOnly;

/// <summary>Upstream's <c>test('outside', ...)</c> at the top of <c>describe-only.test.ts</c>'s file.</summary>
[Explicit("Discovered by DescribeOnlyTests, never run")]
public sealed class OutsideFixture : E2ETest
{
    [Test]
    public void Outside() { }
}

/// <summary>Upstream's <c>describe.only('checkout', ...)</c>, with its nested <c>describe('refunds', ...)</c>.</summary>
[Explicit("Discovered by DescribeOnlyTests, never run")]
[Only]
public sealed class CheckoutFixture : E2ETest
{
    [Test]
    public void Pays() { }

    [Explicit("Discovered by DescribeOnlyTests, never run")]
    public sealed class Refunds : E2ETest
    {
        [Test]
        public void Refunds_a_card() { }
    }
}

/// <summary>Upstream's <c>describe('profile', { only: true }, ...)</c>.</summary>
[Explicit("Discovered by DescribeOnlyTests, never run")]
[Only]
public sealed class ProfileFixture : E2ETest
{
    [Test]
    public void Renames() { }
}

/// <summary>Upstream's <c>describe('settings', ...)</c> with a <c>test.only</c> beside a plain test.</summary>
[Explicit("Discovered by DescribeOnlyTests, never run")]
public sealed class SettingsFixture : E2ETest
{
    [Test]
    public void Sibling() { }

    [Test]
    [Only]
    public void Focused_elsewhere() { }
}

/// <summary>Upstream's CI case: a <c>describe.only</c> beside an unfocused test.</summary>
[Explicit("Discovered by DescribeOnlyTests, never run")]
[Only]
public sealed class CiCheckoutFixture : E2ETest
{
    [Test]
    public void Pays() { }
}

/// <summary>
/// Upstream's <c>describe-only.test.ts</c>, <c>describe('describe.only')</c>. Upstream's <c>runProject</c> runs the file with the <c>e2e</c> runner; the port runs
/// the discovered fixtures through <c>Runner.RunDiscoveredAsync</c>, which makes the host's selection and reports each test it keeps as passed.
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

    private static Task Invoke(DiscoveredTest test, IEnumerable<Type> types)
    {
        foreach (var type in types)
        {
            foreach (var method in type.GetMethods())
            {
                if (test.Key == $"{type.FullName}.{method.Name}")
                {
                    return Task.FromResult(method.Invoke(Activator.CreateInstance(type), null));
                }
            }
        }

        throw new InvalidOperationException($"No test {test.Key}.");
    }

    [Test]
    public async Task Runs_the_focused_groups_and_a_test_only_beside_them_and_nothing_else()
    {
        var config = E2EConfig.Parse("{}", AppContext.BaseDirectory, _ => null);
        var discovered = E2E.NUnit.RunSelection.Discover(Focus, typeof(DescribeOnlyTests).Assembly);

        var outcome = await Runner.RunDiscoveredAsync(config, discovered, test => Invoke(test, Focus));

        E2E.Tests.ReportSchema.AssertValidReport(outcome.Document!);
        Assert.That(outcome.Report.Run.Errors, Is.Empty);
        Assert.That(outcome.ExitCode, Is.EqualTo(0));
        var ran = outcome
            .Report.Run.Results.Where(result => result.Status == E2E.Reports.ResultStatus.Passed)
            .Select(result => string.Join(" > ", result.TitlePath))
            .ToList();
        var unselected = outcome
            .Report.Run.Results.Where(result => !result.Selected)
            .Select(result => $"{string.Join(" > ", result.TitlePath)}: {result.Status}: {result.Skip?.Reason}")
            .ToList();
        Assert.That(
            unselected,
            Is.EquivalentTo(
                new[]
                {
                    "OutsideFixture > Outside: Skipped: not focused by .only",
                    "SettingsFixture > Sibling: Skipped: not focused by .only",
                }
            )
        );
        Assert.That(
            ran,
            Is.EqualTo(
                new[]
                {
                    "CheckoutFixture > Pays",
                    "CheckoutFixture > Refunds > Refunds_a_card",
                    "ProfileFixture > Renames",
                    "SettingsFixture > Focused_elsewhere",
                }
            )
        );
    }

    [Test]
    public async Task Is_refused_in_CI_with_ONLY_IN_CI()
    {
        var config = E2EConfig.Parse("{}", AppContext.BaseDirectory, name => name == "CI" ? "1" : null);
        var discovered = E2E.NUnit.RunSelection.Discover(
            [typeof(CiCheckoutFixture), typeof(OutsideFixture)],
            typeof(DescribeOnlyTests).Assembly
        );

        var outcome = await Runner.RunDiscoveredAsync(config, discovered, test =>
            Invoke(test, [typeof(CiCheckoutFixture), typeof(OutsideFixture)])
        );

        Assert.That(outcome.ExitCode, Is.EqualTo(2));
        Assert.That(outcome.Report.Run.Errors.Select(error => error.Code), Is.EqualTo(new[] { "ONLY_IN_CI" }));
        Assert.That(
            outcome.Report.Run.Results.Where(result => result.Status == E2E.Reports.ResultStatus.Passed),
            Is.Empty
        );
    }
}

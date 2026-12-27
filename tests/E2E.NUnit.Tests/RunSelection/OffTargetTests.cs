// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.NUnit.Tests.SkipAfterFailure;
using NUnit.Framework.Interfaces;

namespace E2E.NUnit.Tests.RunSelection;

/// <summary>
/// .NET-only (upstream's runner schedules no off-target pair; upstream's <c>select.test.ts</c> covers the rule in <c>SelectTests</c>): a
/// framework run skips a test its <c>[Platforms]</c> or <c>[Targets]</c> keep off the target, with no filter, <c>[Only]</c>, or <c>[Fixme]</c>.
/// </summary>
public sealed class OffTargetTests
{
    [OneTimeTearDown]
    public void RemoveResults() => OffTargetResults.Clear();

    [TestCase(nameof(OffTargetFixture.Ios_only), "platform-unavailable", "test declares platforms [ios]")]
    [TestCase(nameof(OffTargetFixture.Other_target_only), "target-unavailable", "test declares targets [other]")]
    [TestCase(nameof(OffTargetFixture.Ios_only_fixme), "platform-unavailable", "test declares platforms [ios]")]
    [TestCase(nameof(OffTargetSerialFixture.Serial_member), "platform-unavailable", "test declares platforms [ios]")]
    public void Skips_an_off_target_test_before_its_body_and_reports_it(string test, string cause, string reason)
    {
        var verdict = NestedRun.Run(test);
        Assert.That(verdict.ResultState.Status, Is.EqualTo(TestStatus.Skipped), verdict.Message);
        Assert.That(verdict.Message, Does.EndWith(reason));

        var fixture = test.StartsWith("Serial", StringComparison.Ordinal)
            ? typeof(OffTargetSerialFixture)
            : typeof(OffTargetFixture);
        var report = JsonNode.Parse(File.ReadAllText(OffTargetResults.ReportOf(fixture)))!;
        E2E.Tests.ReportSchema.AssertValidReport(report);
        var result = report["run"]!["results"]!
            .AsArray()
            .Single(each => (string)each!["titlePath"]!.AsArray()[^1]! == test)!;
        Assert.That((string?)result["status"], Is.EqualTo("skipped"));
        Assert.That((string?)result["skip"]!["cause"], Is.EqualTo(cause));
        Assert.That((bool)result["selected"]!, Is.False);
        Assert.That(result["attempts"]!.AsArray(), Is.Empty);
    }

    [Test]
    public void Runs_a_test_the_target_matches()
    {
        var verdict = NestedRun.Run(nameof(OffTargetFixture.Web_here));
        Assert.That(verdict.ResultState.Status, Is.EqualTo(TestStatus.Passed), verdict.Message);
    }

    [Test]
    public void Refuses_a_target_the_config_does_not_declare()
    {
        var verdict = NestedRun.Run(nameof(OffTargetFixture.Unknown_target));
        Assert.That(verdict.ResultState.Status, Is.EqualTo(TestStatus.Failed), verdict.Message);
        Assert.That(verdict.Message, Does.Contain("names target \"wbe\", which targets does not define"));
        Assert.That(verdict.Message, Does.Not.Contain("must never run"));
    }

    [Test]
    public void Refuses_a_session_consumer_whose_setup_test_is_off_target()
    {
        var verdict = NestedRun.Run(nameof(OffTargetConsumerFixture.Consumes));
        Assert.That(verdict.ResultState.Status, Is.EqualTo(TestStatus.Failed), verdict.Message);
        Assert.That(
            verdict.Message,
            Does.Contain("is required by a session consumer but cannot run on target \"web\"")
        );
    }

    [Test]
    public void Refuses_a_serial_member_that_sets_targets()
    {
        var member = typeof(OverridingSerialFixture).GetMethod(nameof(OverridingSerialFixture.Serial_overrides))!;

        // What the adapter asks of a later member, which starts no session of its own.
        var refused = Assert.Throws<ConfigurationException>(() =>
            new OverridingSerialFixture().TargetOptionsOf(member)
        );
        Assert.That(refused!.Message, Does.Contain("cannot be overridden inside a serial group"));
    }
}

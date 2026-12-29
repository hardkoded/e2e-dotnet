// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using NUnit.Framework.Api;
using NUnit.Framework.Interfaces;
using NUnit.Framework.Internal;

namespace E2E.NUnit.Tests.SerialSession;

/// <summary>
/// .NET-only: <c>[Serial]</c> has no upstream <c>it</c> (upstream's serial groups belong to its runner, e2e-inc/e2e#1056, and the port
/// leaves them to NUnit; hardkoded/e2e-dotnet#1241). Runs <see cref="SerialFixture"/> in a runner of its own and reads each member's result.
/// </summary>
public sealed class SerialSessionTests
{
    private static readonly Lazy<Dictionary<string, ITestResult>> Run = new(RunFixture);

    private static Dictionary<string, ITestResult> RunFixture() =>
        Task.Run(() =>
            {
                var runner = new NUnitTestAssemblyRunner(new DefaultTestAssemblyBuilder());
                runner.Load(typeof(SerialFixture).Assembly, new Dictionary<string, object>());
                var run = runner.Run(
                    TestListener.NULL,
                    TestFilter.FromXml($"<filter><class>{typeof(SerialFixture).FullName}</class></filter>")
                );
                return Leaves(run).ToDictionary(result => result.Test.MethodName!);
            })
            .GetAwaiter()
            .GetResult();

    [Test]
    public void The_report_holds_one_serial_group_with_a_record_for_each_member()
    {
        _ = Run.Value;
        var report = JsonNode.Parse(File.ReadAllText(SerialFixture.ReportPath))!["run"]!;
        var group = report["serialGroups"]!.AsArray().Single()!;
        var results = report["results"]!
            .AsArray()
            .ToDictionary(result => ((string)result!["titlePath"]![0]!).Split('.').Last(), result => result!);

        Assert.That(
            results.Keys,
            Is.EquivalentTo([
                "A_opens_the_page",
                "B_sees_the_page_the_first_opened",
                "C_fails",
                "D_is_skipped_after_the_failure",
            ])
        );
        Assert.That(
            results.Values.Select(result => (string?)result["serialGroupId"]),
            Is.All.EqualTo((string?)group["id"])
        );
        Assert.That(results.Values.Select(result => result["attempts"]!.AsArray().Count), Is.All.EqualTo(0));
        var members = group["attempts"]!.AsArray().Single()!["members"]!.AsArray();
        Assert.That(
            members.Select(member => (string?)member!["status"]),
            Is.EqualTo(["passed", "passed", "failed", "skipped"])
        );
        Assert.That(members.Select(member => (int?)member!["index"]), Is.EqualTo([0, 1, 2, 3]));

        // Each member's steps are its own: the first opened the page and the second only looked.
        Assert.That(
            members[0]!["steps"]!.AsArray().Select(step => (string?)step!["api"]),
            Does.Contain("screen.navigate")
        );
        Assert.That(
            members[1]!["steps"]!.AsArray().Select(step => (string?)step!["api"]),
            Does.Not.Contain("screen.navigate")
        );
        Assert.That((string?)members[2]!["error"]!["message"], Does.Contain("the serial group fails here"));
        Assert.That((string?)members[3]!["skip"]!["cause"], Is.EqualTo("serial-predecessor-failed"));
        Assert.That((string?)members[3]!["skip"]!["reason"], Does.Contain("C_fails\" failed in this group attempt"));
        Assert.That((string?)results["C_fails"]["status"], Is.EqualTo("failed"));
        Assert.That((string?)results["D_is_skipped_after_the_failure"]["status"], Is.EqualTo("skipped"));
    }

    [Test]
    public void Members_keep_one_session_and_the_later_ones_skip_after_a_failure()
    {
        var results = Run.Value;

        Assert.That(
            results[nameof(SerialFixture.A_opens_the_page)].ResultState.Status,
            Is.EqualTo(TestStatus.Passed),
            results[nameof(SerialFixture.A_opens_the_page)].Message
        );
        Assert.That(
            results[nameof(SerialFixture.B_sees_the_page_the_first_opened)].ResultState.Status,
            Is.EqualTo(TestStatus.Passed),
            results[nameof(SerialFixture.B_sees_the_page_the_first_opened)].Message
        );
        Assert.That(results[nameof(SerialFixture.C_fails)].ResultState.Status, Is.EqualTo(TestStatus.Failed));
        Assert.That(
            results[nameof(SerialFixture.D_is_skipped_after_the_failure)].ResultState.Status,
            Is.EqualTo(TestStatus.Skipped)
        );
        Assert.That(SerialFixture.DRan, Is.False);
    }

    private static IEnumerable<ITestResult> Leaves(ITestResult result) =>
        result.HasChildren ? result.Children.SelectMany(Leaves) : [result];
}

[Explicit("Run by SerialSessionTests")]
[Serial]
public sealed class SerialFixture : E2ETest
{
    private static readonly E2EConfig FixtureConfig = E2EConfig.Parse(
        """{ "cache": { "mode": "off" } }""",
        AppContext.BaseDirectory,
        _ => null
    );

    public static bool DRan;

    private static readonly string Results = Path.Combine(
        Path.GetTempPath(),
        "e2e-serial-" + Guid.NewGuid().ToString("N"),
        "results"
    );

    public static string ReportPath => Path.Combine(Path.GetDirectoryName(Results)!, "report.json");

    protected override string? ResultsDirectory => Results;

    protected override E2EConfig Config => FixtureConfig;

    protected override string? BaseUrl => E2E.Playground.Testbed.Url;

    [Test]
    public async Task A_opens_the_page()
    {
        await Screen.NavigateAsync("/wizard");
        await Expect.That(Screen.GetByLabel("Workspace name")).ToBeVisibleAsync();
    }

    [Test, DependsOnTest(nameof(A_opens_the_page))]
    public async Task B_sees_the_page_the_first_opened()
    {
        await Expect.That(Screen.GetByLabel("Workspace name")).ToBeVisibleAsync();
    }

    [Test, DependsOnTest(nameof(B_sees_the_page_the_first_opened))]
    public void C_fails() => Assert.Fail("the serial group fails here");

    [Test]
    public void D_is_skipped_after_the_failure() => DRan = true;
}

// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.TUnit.Tests.EngineContract;

namespace E2E.TUnit.Tests.SerialSession;

/// <summary>
/// .NET-only: <c>[Serial]</c> has no upstream <c>it</c> (upstream's serial groups belong to its runner, e2e-inc/e2e#1056; the NUnit base's
/// counterpart is <c>E2E.NUnit.Tests/SerialSession/SerialSessionTests</c>, hardkoded/e2e-dotnet#2808). Runs <see cref="SerialFixture"/> in a test process of its own and reads each member's result.
/// </summary>
public sealed class SerialSessionTests
{
    [After(Class)]
    public static void RemoveResults() => SerialSessionResults.Clear();

    [Test]
    public async Task Members_keep_one_session_and_the_later_ones_skip_after_a_failure()
    {
        SerialSessionResults.Prepare();
        var (results, _) = await NestedSessionRun.RunAsync(typeof(SerialFixture));

        await Assert.That(results[nameof(SerialFixture.A_opens_the_page)].Result).IsEqualTo("Passed");
        await Assert.That(results[nameof(SerialFixture.B_sees_the_page_the_first_opened)].Result).IsEqualTo("Passed");
        await Assert.That(results[nameof(SerialFixture.C_fails)].Result).IsEqualTo("Failed");
        await Assert.That(results[nameof(SerialFixture.D_is_skipped_after_the_failure)].Result).IsEqualTo("Skipped");
        await Assert.That(File.Exists(SerialSessionResults.MarkerOf("d-ran"))).IsFalse();
    }

    [Test]
    public async Task The_report_holds_one_serial_group_with_a_record_for_each_member()
    {
        SerialSessionResults.Prepare();
        await NestedSessionRun.RunAsync(typeof(SerialFixture));
        var report = JsonNode.Parse(File.ReadAllText(SerialSessionResults.ReportPath))!["run"]!;
        var group = report["serialGroups"]!.AsArray().Single()!;
        var results = report["results"]!
            .AsArray()
            .ToDictionary(result => ((string)result!["titlePath"]![0]!).Split('.').Last(), result => result!);

        await Assert
            .That(results.Keys.Order(StringComparer.Ordinal).ToArray())
            .IsEquivalentTo([
                "A_opens_the_page",
                "B_sees_the_page_the_first_opened",
                "C_fails",
                "D_is_skipped_after_the_failure",
            ]);
        foreach (var result in results.Values)
        {
            await Assert.That((string?)result["serialGroupId"]).IsEqualTo((string?)group["id"]);
        }

        var members = group["attempts"]!.AsArray().Single()!["members"]!.AsArray();
        await Assert
            .That(members.Select(member => (string)member!["status"]!).ToArray())
            .IsEquivalentTo(["passed", "passed", "failed", "skipped"]);

        // Each member's steps are its own: the first opened the page and the second only looked.
        await Assert
            .That(members[0]!["steps"]!.AsArray().Select(step => (string?)step!["api"]))
            .Contains("screen.navigate");
        await Assert
            .That(members[1]!["steps"]!.AsArray().Select(step => (string?)step!["api"]))
            .DoesNotContain("screen.navigate");
        await Assert.That((string?)members[2]!["error"]!["message"]).Contains("the serial group fails here");
        await Assert.That((string?)members[3]!["skip"]!["cause"]).IsEqualTo("serial-predecessor-failed");
        await Assert.That((string?)members[3]!["skip"]!["reason"]).Contains("C_fails\" failed in this group attempt");
        await Assert.That((string?)results["C_fails"]["status"]).IsEqualTo("failed");
        await Assert.That((string?)results["D_is_skipped_after_the_failure"]["status"]).IsEqualTo("skipped");
    }
}

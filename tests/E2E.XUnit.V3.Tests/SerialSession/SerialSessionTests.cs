// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.XUnit.V3.Tests.EngineContract;

namespace E2E.XUnit.V3.Tests.SerialSession;

/// <summary>
/// .NET-only: <c>[Serial]</c> has no upstream <c>it</c> (upstream's serial groups belong to its runner, e2e-inc/e2e#1056; the NUnit base's
/// counterpart is <c>E2E.NUnit.Tests/SerialSession/SerialSessionTests</c>, hardkoded/e2e-dotnet#2808). Runs <see cref="SerialFixture"/> in a test process of its own and reads each member's result.
/// </summary>
public sealed class SerialSessionTests : IDisposable
{
    public void Dispose() => SerialSessionResults.Clear();

    [Fact]
    public async Task Members_keep_one_session_and_the_later_ones_skip_after_a_failure()
    {
        SerialSessionResults.Prepare();
        var (results, _) = await NestedSessionRun.RunAsync(typeof(SerialFixture));

        Assert.Equal("Pass", results[nameof(SerialFixture.A_opens_the_page)].Result);
        Assert.Equal("Pass", results[nameof(SerialFixture.B_sees_the_page_the_first_opened)].Result);
        Assert.Equal("Fail", results[nameof(SerialFixture.C_fails)].Result);
        Assert.Equal("Skip", results[nameof(SerialFixture.D_is_skipped_after_the_failure)].Result);
        Assert.False(File.Exists(SerialSessionResults.MarkerOf("d-ran")));
    }

    [Fact]
    public async Task The_report_holds_one_serial_group_with_a_record_for_each_member()
    {
        SerialSessionResults.Prepare();
        await NestedSessionRun.RunAsync(typeof(SerialFixture));
        var report = JsonNode.Parse(File.ReadAllText(SerialSessionResults.ReportPath))!["run"]!;
        var group = report["serialGroups"]!.AsArray().Single()!;
        var results = report["results"]!
            .AsArray()
            .ToDictionary(result => ((string)result!["titlePath"]![0]!).Split('.').Last(), result => result!);

        Assert.Equal(
            ["A_opens_the_page", "B_sees_the_page_the_first_opened", "C_fails", "D_is_skipped_after_the_failure"],
            results.Keys.Order(StringComparer.Ordinal)
        );
        Assert.All(results.Values, result => Assert.Equal((string?)group["id"], (string?)result["serialGroupId"]));
        var members = group["attempts"]!.AsArray().Single()!["members"]!.AsArray();
        Assert.Equal(
            ["passed", "passed", "failed", "skipped"],
            members.Select(member => (string?)member!["status"]).ToArray()
        );

        // Each member's steps are its own: the first opened the page and the second only looked.
        Assert.Contains("screen.navigate", members[0]!["steps"]!.AsArray().Select(step => (string?)step!["api"]));
        Assert.DoesNotContain("screen.navigate", members[1]!["steps"]!.AsArray().Select(step => (string?)step!["api"]));
        Assert.Contains("the serial group fails here", (string?)members[2]!["error"]!["message"]);
        Assert.Equal("serial-predecessor-failed", (string?)members[3]!["skip"]!["cause"]);
        Assert.Contains("C_fails\" failed in this group attempt", (string?)members[3]!["skip"]!["reason"]);
        Assert.Equal("failed", (string?)results["C_fails"]["status"]);
        Assert.Equal("skipped", (string?)results["D_is_skipped_after_the_failure"]["status"]);
    }
}

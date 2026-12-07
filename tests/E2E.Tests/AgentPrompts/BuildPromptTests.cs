// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;

namespace E2E.Tests.AgentPrompts;

/// <summary>
/// <c>describe('buildPrompt')</c> of <c>agent-prompts.test.ts</c>, over <c>Prompts.BuildPrompt</c>.
/// </summary>
public sealed class BuildPromptTests
{
    private const string Request = "Decide whether the instruction is true for the observation right now.";

    // Upstream's REDACT: the registered value read as its marker.
    private static readonly Redactor Redact = Redactor.For([("token", "hunter2")]);

    /// <summary>One capture at <paramref name="location"/>, prepared as a judgment prepares it.</summary>
    private static PreparedObservation Capture(string? location) =>
        global::E2E.AgentObservation.PrepareObservation(
            new Observation
            {
                Route = "",
                Location = location,
                Revision = "r1",
                Roots = [new SemanticNode(new NodeRef("root", "r1"), Role: "document")],
                Viewport = new TraceViewport(800, 600),
            }.ToSession(),
            new PrepareObservationOptions
            {
                Redactor = Redact,
                MaxBytes = 4_096,
                AppOrigin = "https://app.test",
            }
        );

    /// <summary>The prompt for one capture at <paramref name="location"/>, as a judgment builds it.</summary>
    private static string PromptAt(string? location, bool withholdTree = false) =>
        Prompts.BuildPrompt(
            new PromptInput
            {
                Request = Request,
                Instruction = "the URL path is /tasks",
                Observation = Capture(location),
                WithholdTree = withholdTree,
            }
        );

    [Fact]
    public void Names_a_location_on_the_app_as_its_path() =>
        Assert.Contains(
            "<observation revision=\"r1\" location=\"/tasks\" viewport=\"800x600\">",
            PromptAt("https://app.test/tasks"),
            StringComparison.Ordinal
        );

    [Fact]
    public void Keeps_the_origin_off_the_app_so_another_site_never_reads_as_an_app_route() =>
        Assert.Contains(
            "location=\"https://idp.test/login\"",
            PromptAt("https://idp.test/login"),
            StringComparison.Ordinal
        );

    [Fact]
    public void Keeps_the_query_and_fragment_redacted_as_the_acting_agent_reads_them()
    {
        var prompt = PromptAt("https://app.test/tasks?status=active&token=hunter2#done");
        Assert.Contains(
            "location=\"/tasks?status=active&token=%3Csecret:token%3E#done\"",
            prompt,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain("hunter2", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public void Never_shows_userinfo()
    {
        var prompt = PromptAt("https://user:pw@idp.test/cb");
        Assert.Contains("location=\"https://idp.test/cb\"", prompt, StringComparison.Ordinal);
        Assert.DoesNotContain("user:pw", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public void Keeps_a_location_that_is_no_http_s_URL_as_it_is()
    {
        Assert.Contains("location=\"about:blank\"", PromptAt("about:blank"), StringComparison.Ordinal);
        Assert.Contains(
            "location=\"blob:https://other.test/x\"",
            PromptAt("blob:https://other.test/x"),
            StringComparison.Ordinal
        );
        Assert.Contains(
            "location=\"chrome-error://chromewebdata/\"",
            PromptAt("chrome-error://chromewebdata/"),
            StringComparison.Ordinal
        );
    }

    [Fact]
    public void Cuts_a_long_location_so_a_long_query_cannot_overrun_the_request()
    {
        var prompt = PromptAt("https://app.test/tasks?state=" + new string('a', 3_000));
        Assert.Contains("…\" viewport", prompt, StringComparison.Ordinal);
        Assert.DoesNotContain(new string('a', 300), prompt, StringComparison.Ordinal);
    }

    [Fact]
    public void Cuts_a_long_device_location_too()
    {
        var prompt = PromptAt("com.example / " + new string('x', 300));
        Assert.Contains("…\" viewport", prompt, StringComparison.Ordinal);
        Assert.DoesNotContain(new string('x', 300), prompt, StringComparison.Ordinal);
    }

    [Fact]
    public void Leaves_the_attribute_out_when_the_engine_reports_no_location() =>
        Assert.Contains("<observation revision=\"r1\" viewport=\"800x600\">", PromptAt(null), StringComparison.Ordinal);

    [Fact]
    public void Keeps_a_location_that_is_not_a_URL_inside_its_attribute() =>
        // A device reports `<app> / <screen title>`, and the title is the app's text.
        Assert.Contains(
            "location=\"com.example / Say \\\"hi\\\"\" viewport",
            PromptAt("com.example / Say \"hi\""),
            StringComparison.Ordinal
        );

    [Fact]
    public void Sends_no_location_when_the_tree_is_withheld() =>
        Assert.DoesNotContain(
            "/tasks\"",
            PromptAt("https://app.test/tasks", withholdTree: true),
            StringComparison.Ordinal
        );

    [Fact]
    public void Tells_a_judgment_and_an_extraction_what_the_location_is_evidence_for()
    {
        Assert.Contains(
            "The observation's location is the address of the screen: it is evidence only for an instruction about the address or route",
            Prompts.JudgmentRequest,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "The observation's location is the address of the screen: take a value from it only when the instruction asks about the address or route.",
            Prompts.ExtractRequest,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public void Cuts_a_long_rejected_response_without_splitting_an_emoji_in_half_wherever_the_emoji_falls()
    {
        static string? ResponseLine(int before)
        {
            var rawText = new string('a', before) + "🙂" + new string('b', 100);
            var prompt = Prompts.BuildPrompt(
                new PromptInput
                {
                    Request = Request,
                    Instruction = "the total",
                    Observation = Capture(null),
                    Repair = new PromptRepair { Issue = "not JSON", RawText = rawText },
                }
            );
            return prompt
                .Split('\n')
                .FirstOrDefault(entry => entry.StartsWith("previous response: ", StringComparison.Ordinal));
        }

        // A raw cut at 2,000 code units lands between the halves here.
        Assert.Equal("previous response: " + new string('a', 1999) + "…", ResponseLine(1999));
        // Here the cut before the ellipsis lands between them.
        Assert.Equal("previous response: " + new string('a', 1998) + "…", ResponseLine(1998));
    }
}

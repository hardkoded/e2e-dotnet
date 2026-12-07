// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.ExpectAsyncEmpty;

public sealed class ToBeEmptyTests
{
    private static readonly TimeSpan Soon = TimeSpan.FromMilliseconds(100);

    private static int s_nextId;

    private static readonly Screen Screen = ScreenFixture.Create(
        Node("blank", "textbox", "Search", states: new SemanticNodeStates(Empty: true)),
        Node("filled", "textbox", "Search", value: "ada", states: new SemanticNodeStates(Empty: false)),
        // What the node shows is the engine's to judge: the matcher reads the state alone.
        Node("says-empty", "combobox", "Fruit", text: "Pick one", states: new SemanticNodeStates(Empty: true)),
        Node("no-state", "textbox", "Search", value: ""),
        Node("secret", "textbox", "Password", states: new SemanticNodeStates(Secure: true)),
        Node("twin", "textbox", "One", states: new SemanticNodeStates(Empty: true)),
        Node("twin", "textbox", "Two", states: new SemanticNodeStates(Empty: true))
    );

    private static SemanticNode Node(
        string testId,
        string role,
        string name,
        string? value = null,
        string? text = null,
        SemanticNodeStates? states = null
    ) =>
        new SemanticNode(
            new NodeRef("node-" + Interlocked.Increment(ref s_nextId), ""),
            TestId: testId,
            Role: role,
            Name: name,
            Value: value,
            Text: text,
            States: states
        );

    private static LocatorExpect At(string testId, string? message = null) =>
        Expect.That(Screen.GetByTestId(testId), message);

    [Fact]
    public async Task Reads_the_engine_empty_state()
    {
        await At("blank").ToBeEmptyAsync();
        await At("filled").Not.ToBeEmptyAsync();
        await At("says-empty").ToBeEmptyAsync();
    }

    [Fact]
    public async Task Names_the_wanted_state_and_what_it_read()
    {
        var error = await Fails("ASSERTION_FAILED", () => At("filled", "the search box is clear").ToBeEmptyAsync(Soon));
        Assert.Equal(
            string.Join(
                "\n",
                "the search box is clear: expect.toBeEmpty failed",
                "locator: getByTestId(\"filled\")",
                "expected: empty",
                "observed: not empty (match count 1)"
            ),
            error.Message
        );
        var negated = await Fails("ASSERTION_FAILED", () => At("blank").Not.ToBeEmptyAsync(Soon));
        Assert.Contains("expected: not empty\nobserved: empty", negated.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fails_either_way_on_a_node_the_engine_reports_no_empty_state_for()
    {
        foreach (
            var run in new[]
            {
                () => At("no-state").ToBeEmptyAsync(Soon),
                () => At("no-state").Not.ToBeEmptyAsync(Soon),
            }
        )
        {
            var error = await Fails("ASSERTION_FAILED", run);
            Assert.Contains(
                "observed: no empty state, which this engine does not report",
                error.Message,
                StringComparison.Ordinal
            );
        }
    }

    [Fact]
    public async Task Refuses_to_judge_a_secure_field_whose_value_is_withheld_negated_or_not()
    {
        foreach (var run in new[] { () => At("secret").ToBeEmptyAsync(), () => At("secret").Not.ToBeEmptyAsync() })
        {
            var error = await Fails("POLICY_DENIED", run);
            Assert.Equal("reading values from a secure field is denied: getByTestId(\"secret\")", error.Message);
        }
    }

    [Fact]
    public async Task Keeps_polling_while_nothing_matches_negated_or_not()
    {
        foreach (
            var run in new[] { () => At("nowhere").ToBeEmptyAsync(Soon), () => At("nowhere").Not.ToBeEmptyAsync(Soon) }
        )
        {
            var error = await Fails("ASSERTION_FAILED", run);
            Assert.Contains("observed: no node", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Fails_an_ambiguous_locator_at_once()
    {
        await Fails("LOCATOR_AMBIGUOUS", () => At("twin").ToBeEmptyAsync(Soon));
    }

    private static async Task<TestException> Fails(string code, Func<Task> run)
    {
        var error = await Assert.ThrowsAsync<TestException>(run);
        Assert.Equal(code, error.Code);
        return error;
    }
}

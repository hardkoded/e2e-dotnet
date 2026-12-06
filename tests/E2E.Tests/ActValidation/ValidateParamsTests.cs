// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Internal;

namespace E2E.Tests.ActValidation;

/// <summary>
/// Upstream's <c>describe('validateParams')</c> (<c>act-validation.test.ts</c>). Its sparse-array and <c>undefined</c> tests have no
/// C# counterpart: an array has no holes and a value is never <c>undefined</c>.
/// </summary>
public sealed class ValidateParamsTests
{
    private const string TooBig = "agent.act params exceed 65536 canonical bytes";

    [Fact]
    public void Accepts_an_object_reached_by_two_paths_and_refuses_only_a_real_cycle()
    {
        var address = new Dictionary<string, object?> { ["street"] = "1 Main St", ["city"] = "Springfield" };
        var (projected, _) = ActParams.ValidateParams(
            new Dictionary<string, object?>
            {
                ["billing"] = address,
                ["shipping"] = address,
                ["tags"] = new object[] { address, address },
            },
            "agent.act"
        );
        var one = JsonNode.Parse("{\"street\":\"1 Main St\",\"city\":\"Springfield\"}");
        Assert.True(
            JsonNode.DeepEquals(
                JsonNode.Parse(
                    "{\"billing\":"
                        + one!.ToJsonString()
                        + ",\"shipping\":"
                        + one.ToJsonString()
                        + ",\"tags\":["
                        + one.ToJsonString()
                        + ","
                        + one.ToJsonString()
                        + "]}"
                ),
                projected
            )
        );

        var loop = new Dictionary<string, object?>();
        loop["self"] = new Dictionary<string, object?> { ["loop"] = loop };
        var error = Assert.Throws<TestException>(() => ActParams.ValidateParams(loop, "agent.act"));
        Assert.Equal("agent.act params contains a cycle", error.Message);
    }

    [Fact]
    public void Stops_a_shared_DAG_that_expands_past_the_size_limit_before_it_builds_the_copies()
    {
        object shared = "x";
        for (var level = 0; level < 30; level++)
        {
            shared = new[] { shared, shared };
        }

        AssertTooBig(new Dictionary<string, object?> { ["shared"] = shared });
    }

    [Fact]
    public void Stops_a_large_array_shared_many_times_before_it_copies_it_past_the_size_limit()
    {
        var row = new int[20_000];
        var grid = Enumerable.Repeat<object>(row, 30_000).ToArray();
        AssertTooBig(new Dictionary<string, object?> { ["grid"] = grid });
    }

    [Fact]
    public void Stops_a_long_string_or_key_shared_many_times_before_JSON_writes_out_every_copy()
    {
        object text = new string('x', 65_536 / 4);
        object keyed = new Dictionary<string, object?> { [new string('k', 65_536 / 4)] = 0 };
        for (var level = 0; level < 14; level++)
        {
            text = new[] { text, text };
            keyed = new[] { keyed, keyed };
        }

        foreach (var shared in new[] { text, keyed })
        {
            AssertTooBig(new Dictionary<string, object?> { ["shared"] = shared });
        }
    }

    private static void AssertTooBig(Dictionary<string, object?> parameters)
    {
        var error = Assert.Throws<TestException>(() => ActParams.ValidateParams(parameters, "agent.act"));
        Assert.Equal("INVALID_ARGUMENT", error.Code);
        Assert.Equal(TooBig, error.Message);
    }
}

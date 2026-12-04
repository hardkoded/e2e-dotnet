// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;

namespace E2E.Electron.Tests.Support;

/// <summary>Vitest's <c>toMatchObject</c> over JSON: every property of the expected value is in the actual one.</summary>
internal static class Subset
{
    public static void AssertMatches(JsonNode? actual, string expected)
    {
        var want = JsonNode.Parse(expected);
        Assert.True(Matches(actual, want), $"expected {expected} to match {actual?.ToJsonString()}");
    }

    private static bool Matches(JsonNode? actual, JsonNode? expected)
    {
        switch (expected)
        {
            case JsonObject wanted:
                return actual is JsonObject have
                    && wanted.All(pair => have.ContainsKey(pair.Key) && Matches(have[pair.Key], pair.Value));
            case JsonArray wantedItems:
                return actual is JsonArray haveItems
                    && haveItems.Count == wantedItems.Count
                    && wantedItems.Select((item, index) => Matches(haveItems[index], item)).All(match => match);
            case null:
                return actual is null;
            default:
                return actual is not null && expected.ToJsonString() == actual.ToJsonString();
        }
    }
}

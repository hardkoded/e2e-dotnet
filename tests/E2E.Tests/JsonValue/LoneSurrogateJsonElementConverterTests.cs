// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Internal;

namespace E2E.Tests.JsonValue;

/// <summary>.NET-only: no upstream it. <c>request</c> writes its <c>json</c> body with this converter.</summary>
public sealed class LoneSurrogateJsonElementConverterTests
{
    private static readonly JsonSerializerOptions Options = new()
    {
        Converters = { new LoneSurrogateJsonElementConverter() },
    };

    [Theory]
    [InlineData("""{"a":"x\ud800","b":1}""")]
    [InlineData("""{"a":"x","b":1}""")]
    public void Writes_an_element_as_the_JSON_it_holds(string json)
    {
        var written = JsonSerializer.Serialize(new { value = JsonElement.Parse(json) }, Options);

        Assert.Equal($$"""{"value":{{json}}}""", written);
    }
}

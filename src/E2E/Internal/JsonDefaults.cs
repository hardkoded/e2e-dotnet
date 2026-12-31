// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;

namespace E2E.Internal;

internal static class JsonDefaults
{
    /// <summary>
    /// An observation nests an object and an array per level of the tree, past <see cref="System.Text.Json"/>'s default depth of 64.
    /// Upstream parses with <c>JSON.parse</c>, which has no limit; the depth stays bounded here because a typed read recurses once per
    /// level and a .NET stack overflow cannot be caught.
    /// </summary>
    public const int ObservationDepth = 1000;

    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>
    /// Options that read what a page answered: nested past the default depth, bounded at <see cref="ObservationDepth"/>, with
    /// strings and dictionary keys that may hold a lone surrogate.
    /// </summary>
    public static readonly JsonSerializerOptions ObservationOptions = new(Options)
    {
        MaxDepth = ObservationDepth,
        Converters = { new LoneSurrogateStringConverter(), new LoneSurrogateDictionaryConverter() },
    };
}

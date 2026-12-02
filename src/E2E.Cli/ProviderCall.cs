// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using E2E.Engine;
using E2E.Kernel;
using E2E.Limrun;
using E2E.Mobile.DevFlow;
using E2E.Revyl;
using E2E.TestMu;

namespace E2E.Cli;

/// <summary>
/// A provider factory call of <c>open_session</c>'s <c>engine.options.device</c> or <c>engine.options.browser</c>: the provider the call's
/// package names, and the <c>options</c> it passes (upstream <c>kernel({ region })</c>). There is no upstream counterpart: upstream loads the
/// package and calls its factory, and the port knows only the providers it ships.
/// </summary>
internal sealed record ProviderCall(string Name, JsonElement? Options = null)
{
    private static readonly JsonSerializerOptions Camel = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    private static readonly JsonSerializerOptions Snake = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    private static readonly string[] KernelBodyKeys =
    [
        "stealth",
        "headless",
        "gpu",
        "timeout_seconds",
        "profile",
        "proxy_id",
        "viewport",
        "tags",
    ];

    /// <summary>The options' keys, or empty when the call passes none.</summary>
    private JsonObject? Bag =>
        Options is { ValueKind: JsonValueKind.Object } options
            ? (JsonObject?)JsonNode.Parse(options.GetRawText())
            : null;

    /// <summary>Kernel's options: the create-browser body (<c>timeout_seconds</c> and the rest, any other field in <c>Extra</c>), <c>scope</c> and <c>replay</c>.</summary>
    public KernelOptions KernelOptions()
    {
        var bag = Bag;
        if (bag is null || bag.Count == 0)
        {
            return new KernelOptions();
        }

        var scope = Take(bag, "scope");
        var replay = Take(bag, "replay");
        var body = new JsonObject();
        var extra = new JsonObject();
        foreach (var (key, value) in bag.ToList())
        {
            bag.Remove(key);
            (KernelBodyKeys.Contains(key) ? body : extra)[key] = value;
        }

        var parsed = Read<KernelBrowserParams>(body, Snake, "kernel");
        var options = new KernelOptions
        {
            Stealth = parsed.Stealth,
            Headless = parsed.Headless,
            Gpu = parsed.Gpu,
            TimeoutSeconds = parsed.TimeoutSeconds,
            Profile = parsed.Profile,
            ProxyId = parsed.ProxyId,
            Viewport = parsed.Viewport,
            Tags = parsed.Tags,
            Extra = extra.Count == 0 ? null : extra,
        };
        if (scope is not null)
        {
            options = options with { Scope = Read<BrowserProviderScope>(scope, Camel, "kernel scope") };
        }

        return replay switch
        {
            null => options,
            JsonValue value when value.TryGetValue<bool>(out var on) => options with { Replay = on },
            JsonObject parameters => options with
            {
                ReplayParams = Read<KernelReplayParams>(parameters, Snake, "kernel replay"),
            },
            _ => throw Invalid("kernel replay must be a boolean or an object"),
        };
    }

    /// <summary>TestMu's browser options (<c>browserName</c>, <c>capabilities</c>, ...).</summary>
    public TestMuBrowsersOptions TestMuOptions() =>
        Bag is { Count: > 0 } bag ? Read<TestMuBrowsersOptions>(bag, Camel, "testmu") : new TestMuBrowsersOptions();

    /// <summary>Revyl's browser options: <c>app</c> and <c>url</c> are required.</summary>
    public RevylBrowsersOptions RevylOptions() =>
        Read<RevylBrowsersOptions>(
            Bag ?? throw Invalid("revyl needs options with app and url"),
            Camel,
            "revyl"
        );

    /// <summary>Limrun's options (<c>region</c>, <c>hardTimeout</c>, <c>ios</c>, <c>android</c>), or null when the call passes none.</summary>
    public LimrunSimulatorsOptions? LimrunOptions() =>
        Bag is { Count: > 0 } bag ? Read<LimrunSimulatorsOptions>(bag, Camel, "limrun") : null;

    /// <summary>DevFlow's options (<c>host</c>, <c>port</c>, <c>useBroker</c>, <c>brokerPort</c>, <c>appName</c>), or null when the call passes none.</summary>
    public DevFlowAgentsOptions? DevFlowOptions()
    {
        if (Bag is not { Count: > 0 } bag)
        {
            return null;
        }

        var parsed = Read<DevFlowDto>(bag, Camel, "devflow");
        return new DevFlowAgentsOptions
        {
            Host = parsed.Host ?? "localhost",
            Port = parsed.Port,
            UseBroker = parsed.UseBroker ?? true,
            BrokerPort = parsed.BrokerPort ?? DevFlowAgents.DefaultBrokerPort,
            AppName = parsed.AppName,
        };
    }

    private static JsonNode? Take(JsonObject bag, string key)
    {
        if (!bag.TryGetPropertyValue(key, out var value))
        {
            return null;
        }

        bag.Remove(key);
        return value;
    }

    private static T Read<T>(JsonNode node, JsonSerializerOptions serializer, string what)
    {
        try
        {
            return node.Deserialize<T>(serializer) ?? throw Invalid($"{what} options are empty");
        }
        catch (JsonException cause)
        {
            throw Invalid($"{what} options are not valid: {cause.Message}");
        }
    }

    private static ConfigurationException Invalid(string message) =>
        new("INVALID_ARGUMENT", $"open_session: {message}");

    private sealed record DevFlowDto
    {
        public string? Host { get; init; }

        public int? Port { get; init; }

        public bool? UseBroker { get; init; }

        public int? BrokerPort { get; init; }

        public string? AppName { get; init; }
    }
}

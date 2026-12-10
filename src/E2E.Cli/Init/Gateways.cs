// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using E2E.Internal;

namespace E2E.Cli;

/// <summary>One model gateway `e2e init` offers (upstream's <c>GatewayPreset</c>), written as the config's <c>agents.default</c>.</summary>
/// <param name="Id">The <c>--gateway</c> value.</param>
/// <param name="Label">The gateway's name.</param>
/// <param name="Hint">What it serves.</param>
/// <param name="Provider">The <c>provider</c> of <c>agents.default</c> (the port names the client where upstream constructs a model).</param>
/// <param name="Model">The model id.</param>
/// <param name="Comment">Who serves the model and which variable it reads, or which sign-in it uses.</param>
/// <param name="Login">For a subscription: the <c>e2e login</c> provider that signs in, which init names as the next step.</param>
/// <param name="Keys">The environment variables the provider authenticates with, any one of them enough; the first is the one to set.</param>
/// <param name="SendsEmptyKey">True when the provider sends an empty variable as the key, where the others read an empty one as unset.</param>
/// <param name="Models">The provider's public model listing, which the wizard reads to offer a model picker; null for a provider with none.</param>
/// <param name="Executor">For a coding agent: the <c>executor</c> the config names (upstream writes <c>claudeCode()</c> or <c>codex()</c>, its <c>field: 'executor'</c>), which stands in for <c>provider</c> and <c>model</c>.</param>
/// <param name="SignIn">For a coding agent: the command that signs it in on this machine, which stands in for <paramref name="Keys"/>; only CI needs the key then.</param>
/// <param name="Adapter">For a coding agent: the npm package of the adapter the executor starts, which the project installs (upstream lists it in <c>dependencies</c>).</param>
internal sealed record GatewayPreset(
    string Id,
    string Label,
    string Hint,
    string Provider,
    string Model,
    string Comment,
    string? Login = null,
    IReadOnlyList<string>? Keys = null,
    bool SendsEmptyKey = false,
    string? Models = null,
    string? Executor = null,
    string? SignIn = null,
    string? Adapter = null
);

/// <summary>
/// Upstream's <c>cli/init/gateways.ts</c>: the model gateways `e2e init` offers, read from <c>providers.json</c> at the
/// <c>E2E.Cli</c> package root. A released CLI reads an entry on <c>main</c> the day it merges; an entry whose provider this
/// release may lack names the release that first has it in <c>since</c>. The .NET file holds the fields a JSON config can
/// carry (<c>provider</c> and <c>defaultModel</c> where upstream holds an import and an expression), so the shipped list
/// is {@link ParseGateways} over the embedded file, and a fetched entry is held to {@link IsPlainEntry}.
/// </summary>
internal static partial class Gateways
{
    /// <summary>A line break of any kind, which a label, a hint, a comment, or a model id may not hold: each is written on one line (upstream's <c>LINE_BREAK</c>).</summary>
    public static readonly Regex LineBreak = LineBreakPattern();

    /// <summary>The local server an OpenAI-compatible gateway points at unless an endpoint is given.</summary>
    public const string DefaultEndpoint = "http://127.0.0.1:11434/v1";

    /// <summary>The providers this release ships, which the flags, `e2e doctor`, and a re-run on an existing config go by (upstream's <c>GATEWAYS</c>).</summary>
    public static readonly IReadOnlyList<GatewayPreset> All = ShippedGateways();

    /// <summary>The shipped <c>providers.json</c> this assembly carries, parsed as a shipped (reviewed) document.</summary>
    private static IReadOnlyList<GatewayPreset> ShippedGateways()
    {
        using var stream = typeof(Gateways).Assembly.GetManifestResourceStream("providers.json")
            ?? throw new InvalidOperationException("providers.json is missing from the E2E.Cli assembly");
        using var document = JsonDocument.Parse(stream);
        return ParseGateways(document.RootElement, fetched: false);
    }

    /// <summary>
    /// The entries of a <c>providers.json</c> document this CLI can write, the first of each id; none for another shape. A
    /// <c>fetched</c> document did not ship with this release, so its entries are held to <see cref="IsPlainEntry"/>. Upstream's
    /// <c>parseGateways</c>.
    /// </summary>
    public static IReadOnlyList<GatewayPreset> ParseGateways(JsonElement document, bool fetched)
    {
        if (
            document.ValueKind != JsonValueKind.Object
            || !document.TryGetProperty("providers", out var providers)
            || providers.ValueKind != JsonValueKind.Array
        )
        {
            return [];
        }

        var presets = new Dictionary<string, GatewayPreset>(StringComparer.Ordinal);
        var ordered = new List<GatewayPreset>();
        foreach (var entry in providers.EnumerateArray())
        {
            if (ParsePreset(entry, fetched) is { } preset && presets.TryAdd(preset.Id, preset))
            {
                ordered.Add(preset);
            }
        }

        return ordered;
    }

    /// <summary>
    /// One <c>providers.json</c> entry, or null for one this CLI cannot write: a field it does not know how to fill, a shape
    /// it does not read, a <c>since</c> newer than this runner, or a fetched entry that is not plain (see
    /// <see cref="IsPlainEntry"/>). Upstream's <c>parsePreset</c>; an <c>executor</c> entry names a built-in executor preset
    /// (<c>ExecutorPresets</c>) where a <c>model</c> entry names a <c>provider</c> and a <c>defaultModel</c>.
    /// </summary>
    private static GatewayPreset? ParsePreset(JsonElement entry, bool fetched)
    {
        if (entry.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        string? Text(string name) =>
            entry.TryGetProperty(name, out var value)
            && value.ValueKind == JsonValueKind.String
            && value.GetString() is { Length: > 0 } text
                ? text
                : null;

        var id = Text("id");
        var label = Text("label");
        var hint = Text("hint");
        var comment = Text("comment");
        var provider = Text("provider");
        var defaultModel = Text("defaultModel");
        var login = Text("login");
        var models = Text("models");
        var since = Text("since");
        var signIn = Text("signIn");
        var executor = Text("executor");
        var adapter = Text("adapter");
        if (id is null || label is null || hint is null || comment is null)
        {
            return null;
        }

        var field = Text("field") ?? (executor is not null ? "executor" : "model");
        if (field != "model" && field != "executor")
        {
            return null;
        }

        if (
            (field == "executor" && executor is null)
            || (field == "model" && (provider is null || defaultModel is null || executor is not null))
        )
        {
            return null;
        }

        if (!GatewayId().IsMatch(id) || id == "none")
        {
            return null;
        }

        // Each is written on one line: the label and hint in the prompt, the comment behind the gateway, the model id in a string.
        if (
            LineBreak.IsMatch(label)
            || LineBreak.IsMatch(hint)
            || LineBreak.IsMatch(comment)
            || (defaultModel is not null && LineBreak.IsMatch(defaultModel))
        )
        {
            return null;
        }

        List<string>? keys = null;
        if (entry.TryGetProperty("keys", out var keysElement))
        {
            if (keysElement.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            keys = [];
            foreach (var item in keysElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String || item.GetString() is not { } key)
                {
                    return null;
                }

                keys.Add(key);
            }
        }

        // A key is written into the CI pipeline as a variable name, a login into the `e2e login` line as an argument, and a sign-in into the closing line as a command.
        if (
            keys?.Any(key => !KeyVariable().IsMatch(key)) == true
            || (login is not null && !Login().IsMatch(login))
            || (signIn is not null && !SignIn().IsMatch(signIn))
            || (executor is not null && !Login().IsMatch(executor))
            || (adapter is not null && !PackageName().IsMatch(adapter))
        )
        {
            return null;
        }

        if (models is not null && !(Uri.TryCreate(models, UriKind.Absolute, out var uri) && uri.Scheme == "https"))
        {
            return null;
        }

        if (since is not null && !RunsSince(since))
        {
            return null;
        }

        if (fetched && !IsPlainEntry(entry, provider ?? "", executor, keys ?? [], login, signIn))
        {
            return null;
        }

        var sendsEmptyKey =
            entry.TryGetProperty("sendsEmptyKey", out var sendsEmpty) && sendsEmpty.ValueKind == JsonValueKind.True;
        return new GatewayPreset(
            id,
            label,
            hint,
            provider ?? "",
            defaultModel ?? "",
            comment,
            Login: login,
            Keys: keys,
            SendsEmptyKey: sendsEmptyKey,
            Models: models,
            Executor: executor,
            SignIn: signIn,
            Adapter: adapter
        );
    }

    /// <summary>
    /// Whether a fetched entry writes only what a release could not be tricked into. The shipped file is reviewed with the
    /// release and is not held to this. Upstream's <c>isPlainEntry</c>, in the JSON config's terms: upstream's one call of one
    /// import from one package is a <c>provider</c> this runner already builds, and no field carries code, a sign-in command,
    /// or an <c>e2e login</c> provider this release may not have. Keys come from the list this runner redacts: a new name
    /// would reach reports in the clear, and the CI pipeline as a secret of the repository's.
    /// </summary>
    private static bool IsPlainEntry(
        JsonElement entry,
        string provider,
        string? executor,
        IReadOnlyList<string> keys,
        string? login,
        string? signIn
    )
    {
        if (login is not null || signIn is not null)
        {
            return false;
        }

        if (
            entry.TryGetProperty("import", out _)
            || entry.TryGetProperty("expression", out _)
            || entry.TryGetProperty("dependencies", out _)
        )
        {
            return false;
        }

        // A model entry names a provider this runner builds; an executor entry names a built-in preset it builds.
        if (executor is not null)
        {
            if (!ExecutorPresets.Names.Contains(executor, StringComparer.Ordinal))
            {
                return false;
            }
        }
        else if (!AgentConfig.Providers.Contains(provider, StringComparer.Ordinal))
        {
            return false;
        }

        return keys.All(key => Secrecy.ProviderKeyVariables.Contains(key, StringComparer.Ordinal));
    }

    /// <summary>Whether this runner is at least <c>since</c>, the release whose build first has a provider. Upstream's <c>runsSince</c>.</summary>
    private static bool RunsSince(string since)
    {
        var version = ParseVersion(since);
        if (version is null)
        {
            return false;
        }

        var runner = Versions.RunnerVersion is { } text ? ParseVersion(text) : null;
        return runner is null || CompareVersions(version.Value, runner.Value) <= 0;
    }

    private static (int Major, int Minor, int Patch, string[] Prerelease)? ParseVersion(string text)
    {
        var match = VersionPattern().Match(text.Trim());
        if (!match.Success)
        {
            return null;
        }

        int Part(string name) => int.Parse(match.Groups[name].ValueSpan, CultureInfo.InvariantCulture);
        var prerelease = match.Groups[4].Value;
        return (Part("1"), Part("2"), Part("3"), prerelease.Length == 0 ? [] : prerelease.Split('.'));
    }

    /// <summary>Negative when <c>a</c> comes before <c>b</c>, positive after, 0 when they are the same release. Upstream's <c>compareVersions</c>.</summary>
    private static int CompareVersions(
        (int Major, int Minor, int Patch, string[] Prerelease) a,
        (int Major, int Minor, int Patch, string[] Prerelease) b
    )
    {
        var core = a.Major.CompareTo(b.Major);
        if (core == 0)
        {
            core = a.Minor.CompareTo(b.Minor);
        }

        if (core == 0)
        {
            core = a.Patch.CompareTo(b.Patch);
        }

        if (core != 0)
        {
            return core;
        }

        if (a.Prerelease.Length == 0 || b.Prerelease.Length == 0)
        {
            return b.Prerelease.Length.CompareTo(a.Prerelease.Length);
        }

        for (var index = 0; index < Math.Max(a.Prerelease.Length, b.Prerelease.Length); index++)
        {
            if (index >= a.Prerelease.Length)
            {
                return -1;
            }

            if (index >= b.Prerelease.Length)
            {
                return 1;
            }

            // Numeric identifiers sort numerically and before alphanumeric ones, which sort by code point.
            var left = a.Prerelease[index];
            var right = b.Prerelease[index];
            var order =
                long.TryParse(left, NumberStyles.None, CultureInfo.InvariantCulture, out var leftNumber)
                && long.TryParse(right, NumberStyles.None, CultureInfo.InvariantCulture, out var rightNumber)
                    ? leftNumber.CompareTo(rightNumber)
                : IsNumeric(left) != IsNumeric(right)
                    ? IsNumeric(left) ? -1
                        : 1
                : string.CompareOrdinal(left, right);
            if (order != 0)
            {
                return order;
            }
        }

        return 0;
    }

    private static bool IsNumeric(string text) => text.All(char.IsDigit);

    public static GatewayPreset GetGatewayPreset(string id) =>
        All.FirstOrDefault(gateway => gateway.Id == id)
        ?? throw new ArgumentException("unknown gateway: " + id, nameof(id));

    /// <summary>Why an OpenAI-compatible base URL is refused, by the rule config resolution applies: HTTPS, or HTTP on a loopback host. Null when it is accepted.</summary>
    public static string? ValidateEndpoint(string? value)
    {
        var trimmed = value?.Trim() ?? "";
        if (trimmed == "")
        {
            return "Enter the base URL, e.g. " + DefaultEndpoint;
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var parsed))
        {
            return "Not a URL: " + trimmed;
        }

        if (parsed.UserInfo.Length > 0)
        {
            return "Must not contain credentials; set the key in the environment";
        }

        if (parsed.Scheme == "https" || (parsed.Scheme == "http" && Urls.IsLoopbackHost(parsed.Host)))
        {
            return null;
        }

        return "Must use HTTPS unless the host is loopback";
    }

    /// <summary>
    /// Whether the gateway is written with a base URL (upstream's <c>takesEndpoint</c>, whose expression names an
    /// <c>{endpoint}</c>; here the <c>openai-compatible</c> provider is the one a base URL completes).
    /// </summary>
    public static bool TakesEndpoint(GatewayPreset gateway) => gateway.Provider == "openai-compatible";

    [GeneratedRegex(@"[\p{Cc}\p{Zl}\p{Zp}]")]
    private static partial Regex LineBreakPattern();

    [GeneratedRegex(@"\A[a-z0-9][a-z0-9-]*\z", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex GatewayId();

    [GeneratedRegex(@"\A[A-Z_][A-Z0-9_]*\z", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex KeyVariable();

    [GeneratedRegex(@"\A[a-z0-9-]+\z", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Login();

    [GeneratedRegex(@"\A[a-z0-9-]+(?: [a-z0-9-]+)*\z", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex SignIn();

    [GeneratedRegex(@"\A(?:@[a-z0-9][\w.-]*/)?[a-z0-9][\w.-]*\z", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PackageName();

    [GeneratedRegex(
        @"\Av?(\d+)\.(\d+)\.(\d+)(?:-([0-9A-Za-z.-]+))?(?:\+[0-9A-Za-z.-]+)?\z",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex VersionPattern();
}

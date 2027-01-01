// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace E2E.Cli;

/// <summary>One model a provider lists (upstream's <c>ListedModel</c>).</summary>
/// <param name="Id">The model id.</param>
/// <param name="Name">The display name, when the listing has one that differs from the id.</param>
internal sealed record ListedModel(string Id, string? Name = null);

/// <summary>
/// Upstream's <c>cli/init/catalog.ts</c>: what the <c>e2e init</c> wizard reads over the network before it asks about the
/// model: the provider and reporter lists on <c>main</c>, so an entry added to <c>providers.json</c> is offered without a release, and
/// the models a provider lists publicly. Both are optional: offline, the wizard offers the providers this release ships
/// and writes each one's default model. The list on <c>main</c> only adds entries, and a fetched one the JSON config
/// cannot hold is skipped (see <c>Gateways.IsPlainEntry</c> and <c>Observability.IsPlainEntry</c>).
/// </summary>
internal static partial class Catalog
{
    /// <summary>The <c>providers.json</c> on <c>main</c> .NET builds from (upstream's <c>CATALOG_URL</c>).</summary>
    internal const string CatalogUrl =
        "https://raw.githubusercontent.com/hardkoded/e2e-dotnet/main/src/E2E.Cli/providers.json";

    /// <summary>The provider list is a few kilobytes; a wizard question should not wait longer than this on a bad connection.</summary>
    private static readonly TimeSpan CatalogTimeout = TimeSpan.FromMilliseconds(2500);

    /// <summary>The model list is large; a wizard question should not wait longer than this on a bad connection.</summary>
    private static readonly TimeSpan ModelsTimeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// The providers and observability reporters to offer: the ones this release ships, and any <c>main</c> has added
    /// since, highest <c>priority</c> first. The shipped lists alone when GitHub does not answer in time. Upstream's
    /// <c>loadCatalog</c>. A caller cancellation is not a failed read: it propagates, so the wizard can cancel as at any
    /// question.
    /// </summary>
    public static async Task<(
        IReadOnlyList<GatewayPreset> Gateways,
        IReadOnlyList<ObservabilityPreset> Observability
    )> LoadCatalogAsync(HttpMessageHandler? handler = null, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<GatewayPreset> gateways;
        IReadOnlyList<ObservabilityPreset> observability;
        try
        {
            using var document = await FetchJsonAsync(CatalogUrl, CatalogTimeout, handler, cancellationToken)
                .ConfigureAwait(false);
            gateways = Cli.Gateways.ParseGateways(document.RootElement, fetched: true);
            observability = Cli.Observability.ParseObservability(document.RootElement, fetched: true);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
#pragma warning disable CA1031 // Any failure to read the list on main offers the shipped entries, as upstream.
        catch (Exception)
#pragma warning restore CA1031
        {
            return (Cli.Gateways.All, Cli.Observability.All);
        }

        return (Merge(Cli.Gateways.All, gateways), Merge(Cli.Observability.All, observability));
    }

    /// <summary>The shipped entries and the fetched ones that add to them, highest priority first (upstream's <c>merge</c>).</summary>
    private static IReadOnlyList<TPreset> Merge<TPreset>(IReadOnlyList<TPreset> shipped, IReadOnlyList<TPreset> latest)
        where TPreset : CatalogEntry
    {
        // The prompt shows the label alone, so an added entry under a shipped one's would pass for it.
        static string Name(TPreset preset) => preset.Label.Trim().ToLowerInvariant();
        var added = latest.Where(fetched =>
            !shipped.Any(bundled => bundled.Id == fetched.Id || Name(bundled) == Name(fetched))
        );
        return [.. shipped.Concat(added).OrderByDescending(preset => preset.Priority ?? 0)];
    }

    /// <summary>
    /// The models at a provider's public <c>/models</c> URL that an agent step can run on, as far as the listing says: language models that
    /// take tools and images over the chat endpoint, newest first where it dates them. Throws when the provider does not answer with a list.
    /// </summary>
    public static async Task<IReadOnlyList<ListedModel>> ListModelsAsync(
        string url,
        HttpMessageHandler? handler = null,
        CancellationToken cancellationToken = default
    )
    {
        var host = new Uri(url).Host;
        JsonDocument body;
        try
        {
            body = await FetchJsonAsync(url, ModelsTimeout, handler, cancellationToken).ConfigureAwait(false);
        }
        catch (JsonException)
        {
            throw new InvalidDataException(host + " sent no model list");
        }

        using (body)
        {
            if (
                body.RootElement.ValueKind != JsonValueKind.Object
                || !body.RootElement.TryGetProperty("data", out var data)
                || data.ValueKind != JsonValueKind.Array
            )
            {
                throw new InvalidDataException(host + " sent no model list");
            }

            var models = new List<(ListedModel Model, double Date)>();
            foreach (var entry in data.EnumerateArray())
            {
                if (Read(entry) is { } listed)
                {
                    models.Add(listed);
                }
            }

            return [.. models.OrderByDescending(model => model.Date).Select(model => model.Model)];
        }
    }

    /// <summary>The JSON at <paramref name="url"/>, bounded by <paramref name="timeout"/> and the caller's token (upstream's <c>fetchJson</c>).</summary>
    private static async Task<JsonDocument> FetchJsonAsync(
        string url,
        TimeSpan timeout,
        HttpMessageHandler? handler,
        CancellationToken cancellationToken
    )
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeout);
        using var http = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
        http.Timeout = Timeout.InfiniteTimeSpan;
        http.DefaultRequestHeaders.UserAgent.ParseAdd("E2E.Cli/" + (Versions.RunnerVersion ?? "0.0.0"));
        http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        var host = new Uri(url).Host;
        using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, limit.Token)
            .ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                host + " answered " + ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture)
            );
        }

        var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
        await using (stream.ConfigureAwait(false))
        {
            return await JsonDocument.ParseAsync(stream, cancellationToken: limit.Token).ConfigureAwait(false);
        }
    }

    private static (ListedModel Model, double Date)? Read(JsonElement entry)
    {
        if (entry.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (
            !entry.TryGetProperty("id", out var idElement)
            || idElement.ValueKind != JsonValueKind.String
            || idElement.GetString() is not { } id
            || !ModelId().IsMatch(id)
        )
        {
            return null;
        }

        if (
            entry.TryGetProperty("type", out var type)
            && type.ValueKind == JsonValueKind.String
            && type.GetString() != "language"
        )
        {
            return null;
        }

        if (
            entry.TryGetProperty("supported_parameters", out var parameters)
            && parameters.ValueKind == JsonValueKind.Array
            && !parameters
                .EnumerateArray()
                .Any(item => item.ValueKind == JsonValueKind.String && item.GetString() == "tools")
        )
        {
            return null;
        }

        // Vercel names the inputs under `modalities`, OpenRouter under `architecture`.
        JsonElement? inputs = null;
        if (entry.TryGetProperty("modalities", out var modalities) && modalities.ValueKind == JsonValueKind.Object)
        {
            inputs = modalities.TryGetProperty("input", out var input) ? input : null;
        }
        else if (
            entry.TryGetProperty("architecture", out var architecture)
            && architecture.ValueKind == JsonValueKind.Object
        )
        {
            inputs = architecture.TryGetProperty("input_modalities", out var input) ? input : null;
        }

        if (
            inputs is { ValueKind: JsonValueKind.Array } list
            && !list.EnumerateArray().Any(item => item.ValueKind == JsonValueKind.String && item.GetString() == "image")
        )
        {
            return null;
        }

        // A batch-only model answers no chat request.
        if (
            entry.TryGetProperty("endpoints", out var endpoints)
            && endpoints.ValueKind == JsonValueKind.Array
            && !endpoints
                .EnumerateArray()
                .Any(item =>
                    item.ValueKind == JsonValueKind.String
                    && item.GetString()!.EndsWith("/chat/completions", StringComparison.Ordinal)
                )
        )
        {
            return null;
        }

        var date = 0d;
        if (entry.TryGetProperty("released", out var released) && released.ValueKind == JsonValueKind.Number)
        {
            date = released.GetDouble();
        }
        else if (entry.TryGetProperty("created", out var created) && created.ValueKind == JsonValueKind.Number)
        {
            date = created.GetDouble();
        }

        string? name = null;
        if (entry.TryGetProperty("name", out var nameElement) && nameElement.ValueKind == JsonValueKind.String)
        {
            var text = nameElement.GetString();
            name = text == id ? null : text;
        }

        return (new ListedModel(id, name), date);
    }

    /// <summary>A model id is written into the config as a string.</summary>
    [GeneratedRegex(@"\A[A-Za-z0-9_.:/@+~-]+\z", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ModelId();
}

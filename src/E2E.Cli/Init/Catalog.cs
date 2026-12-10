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
/// Upstream's <c>cli/init/catalog.ts</c>: what the <c>e2e init</c> wizard reads over the network before it asks about the model, the models a
/// provider lists publicly. It is optional: offline, the wizard writes the gateway's default model. Not ported: <c>loadGateways</c>, which reads
/// the provider list on <c>main</c> (an added provider is a call of an npm package, which a .NET config cannot hold).
/// </summary>
internal static partial class Catalog
{
    /// <summary>The model list is large; a wizard question should not wait longer than this on a bad connection.</summary>
    private static readonly TimeSpan ModelsTimeout = TimeSpan.FromSeconds(10);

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
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(ModelsTimeout);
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

        JsonDocument body;
        try
        {
            var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
            await using (stream.ConfigureAwait(false))
            {
                body = await JsonDocument.ParseAsync(stream, cancellationToken: limit.Token).ConfigureAwait(false);
            }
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

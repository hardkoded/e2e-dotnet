// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Cli;

/// <summary>The answers <see cref="ModelChoice.ChooseModelAsync"/> starts from (upstream's <c>ModelAnswers</c>).</summary>
/// <param name="Gateway">A gateway id, or <c>none</c>.</param>
/// <param name="Endpoint">The base URL for an OpenAI-compatible gateway.</param>
/// <param name="Model">The model id given with <c>--model</c>.</param>
/// <param name="Yes">Whether <c>--yes</c> answers what no flag did, with each gateway's defaults.</param>
internal sealed record ModelAnswers(string? Gateway, string? Endpoint, string? Model, bool Yes);

/// <summary>What <see cref="ModelChoice.ChooseModelAsync"/> decided: the model to scaffold (null for none), or a cancel.</summary>
/// <param name="Model">The model to scaffold; null for deterministic tests only.</param>
/// <param name="Cancelled">Whether a question was cancelled.</param>
internal sealed record ModelChoiceResult(ScaffoldModel? Model, bool Cancelled = false);

/// <summary>Upstream's <c>cli/init/model-choice.ts</c>: the <c>e2e init</c> questions about who runs the agent steps: the gateway, its endpoint, and its model.</summary>
internal static class ModelChoice
{
    /// <summary>The gateway <c>--yes</c> picks; the choice is written into the config either way.</summary>
    public const string DefaultGateway = "vercel";

    /// <summary>How many models the picker shows at once; typing narrows the rest.</summary>
    private const int VisibleModels = 10;

    /// <summary>
    /// Asks whatever <paramref name="given"/> leaves open and returns the model to scaffold, none for deterministic tests only, or a cancel.
    /// The gateway is a visible choice, not a runner default: the config names its provider.
    /// </summary>
    public static async Task<ModelChoiceResult> ChooseModelAsync(
        ModelAnswers given,
        IInitPrompts prompts,
        TextWriter output,
        Action<string> warn,
        HttpMessageHandler? handler,
        CancellationToken cancellationToken
    )
    {
        // A flag names a provider this release ships; only the question offers the ones added since.
        var gateways = given.Gateway is not null
            ? Gateways.All
            : await OfferedGatewaysAsync(output, handler, cancellationToken).ConfigureAwait(false);
        if (gateways is null)
        {
            return new ModelChoiceResult(null, Cancelled: true);
        }

        var id = given.Gateway
            ?? prompts.Select(
                "Which model gateway for agent steps?",
                [
                    .. gateways.Select(preset => new PromptOption(preset.Id, preset.Label, preset.Hint)),
                    new PromptOption("none", "None", "deterministic tests only; add a gateway later"),
                ],
                DefaultGateway
            );
        if (id is null)
        {
            return new ModelChoiceResult(null, Cancelled: true);
        }

        var gateway = gateways.FirstOrDefault(preset => preset.Id == id);
        if (gateway is null)
        {
            if (id != "none")
            {
                throw new ArgumentException(
                    "Unknown gateway "
                        + id
                        + "; one of "
                        + string.Join(", ", gateways.Select(preset => preset.Id).Append("none"))
                );
            }

            if (given.Model is not null)
            {
                warn("Ignoring --model: no gateway was chosen");
            }

            return new ModelChoiceResult(null);
        }

        if (gateway.Executor is not null)
        {
            // A coding agent picks its own model.
            if (given.Model is not null)
            {
                warn("Ignoring --model: " + gateway.Label + " picks its own model");
            }

            return new ModelChoiceResult(new ScaffoldModel(gateway));
        }

        string? endpoint = null;
        if (Gateways.TakesEndpoint(gateway))
        {
            var answer = given.Endpoint
                ?? (
                    given.Yes
                        ? Gateways.DefaultEndpoint
                        : prompts.Text(
                            "Base URL of the OpenAI-compatible API",
                            Gateways.DefaultEndpoint,
                            Gateways.ValidateEndpoint
                        )
                );
            if (answer is null)
            {
                return new ModelChoiceResult(null, Cancelled: true);
            }

            endpoint = answer.Trim();
        }

        var model = given.Model;
        if (model is null && !given.Yes)
        {
            var picked = await PickModelAsync(gateway, prompts, output, handler, cancellationToken)
                .ConfigureAwait(false);
            if (picked.Cancelled)
            {
                return new ModelChoiceResult(null, Cancelled: true);
            }

            model = picked.Model;
        }

        return new ModelChoiceResult(new ScaffoldModel(gateway, endpoint, model));
    }

    /// <summary>
    /// The providers to ask about, or null for a cancel while the list on <c>main</c> loads, as at any question (upstream's
    /// <c>offeredGateways</c>; the console line stands in for clack's spinner, whose cancel stops the download).
    /// </summary>
    private static async Task<IReadOnlyList<GatewayPreset>?> OfferedGatewaysAsync(
        TextWriter output,
        HttpMessageHandler? handler,
        CancellationToken cancellationToken
    )
    {
        output.WriteLine("Loading providers");
        try
        {
            return await Catalog.LoadGatewaysAsync(handler, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    /// <summary>
    /// The model picked from the gateway's public listing, searchable by id or name. No model, for the gateway's default, when it publishes no
    /// listing or the listing cannot be read.
    /// </summary>
    private static async Task<(string? Model, bool Cancelled)> PickModelAsync(
        GatewayPreset gateway,
        IInitPrompts prompts,
        TextWriter output,
        HttpMessageHandler? handler,
        CancellationToken cancellationToken
    )
    {
        if (gateway.Models is null)
        {
            return (null, false);
        }

        output.WriteLine("Loading " + Program.Clean(gateway.Label) + " models");
        IReadOnlyList<ListedModel> models;
        try
        {
            models = await Catalog.ListModelsAsync(gateway.Models, handler, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception cause)
            when (cause is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            output.WriteLine(
                "Could not load the "
                    + Program.Clean(gateway.Label)
                    + " models ("
                    + Program.Clean(cause is OperationCanceledException ? "timed out" : cause.Message)
                    + "); using "
                    + gateway.Model
                    + ", change it in e2e.config.json"
            );
            return (null, false);
        }

        output.WriteLine(
            Program.Clean(gateway.Label)
                + " serves "
                + models.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + " models for agent steps"
        );
        if (models.Count == 0)
        {
            return (null, false);
        }

        // The default leads, so the list opens at its top with the newest models under it.
        var ordered = models
            .Where(model => model.Id == gateway.Model)
            .Concat(models.Where(model => model.Id != gateway.Model))
            .ToList();
        var picked = prompts.Autocomplete(
            "Which model? Type to search, such as \"claude sonnet\".",
            [.. ordered.Select(model => new PromptOption(model.Id, model.Id, model.Name))],
            ordered[0].Id == gateway.Model ? gateway.Model : null,
            (search, option) => MatchesEveryWord(search, option.Value + " " + (option.Hint ?? "")),
            VisibleModels
        );
        return picked is null ? (null, true) : (picked, false);
    }

    /// <summary>Whether <paramref name="text"/> holds every word of <paramref name="search"/>, in any order and letter case, so <c>sonnet claude</c> finds <c>anthropic/claude-sonnet-5</c>.</summary>
    internal static bool MatchesEveryWord(string search, string text) =>
        search
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .All(word => text.Contains(word, StringComparison.OrdinalIgnoreCase));
}

// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using E2E.Internal;

namespace E2E.Engine;

/// <summary>
/// Assembles the v2 web engine, as upstream's <c>definition.ts</c> and the <c>prepareWeb</c> of its <c>worker.ts</c>. .NET-only holder name:
/// C# has no free functions. <see cref="WebEngineAdapter"/> holds the implementation of each member; <see cref="WebEngine.Create"/> returns it.
/// </summary>
internal static class WebDefinition
{
    /// <summary>
    /// The web engine of <paramref name="options"/> on contract v2. Upstream's <c>defineWebEngine</c>.
    /// <paramref name="adapter"/> builds the object that holds one prepare's leases or one worker's browser.
    /// </summary>
    internal static Engine<WebResource> DefineWebEngine(
        WebEngineOptions options,
        Func<WebEngineOptions, WebEngineAdapter>? adapter = null
    )
    {
        ArgumentNullException.ThrowIfNull(options);
        var create = adapter ?? (settings => new WebEngineAdapter(settings));
        // Answers what the options alone decide; it starts nothing, so it has nothing to dispose.
        var facts = create(options);
        IEngine engine = facts;
        return new Engine<WebResource>
        {
            Name = engine.Name,
            Version = engine.Version,
            Platform = engine.Platform,
            Secrets = engine.Secrets.Count == 0 ? null : engine.Secrets,
            AppIdentity = engine.AppIdentity,
            Validate = engine.Validate,
            ReplayProfile = facts.ReplayProfile,
            Doctor = info => facts.DoctorAsync(info, info.Signal),
            Prepare = prepare => PrepareWebAsync(create(options), prepare),
            Start = start => WebWorker.StartAsync(create(options), start),
        };
    }

    /// <summary>
    /// Checks the run's settings, reads the init scripts, and installs the browser the engine launches or leases one per worker slot from the
    /// provider. Upstream's <c>prepareWeb</c>. A provider's workers each get a <see cref="WebResource"/>, and the result's <c>Dispose</c> releases what was leased.
    /// </summary>
    private static async Task<EnginePrepareResult<WebResource>> PrepareWebAsync(
        WebEngineAdapter adapter,
        EnginePrepareOptions options
    )
    {
        ArgumentNullException.ThrowIfNull(options);
        _ = adapter.ContextSettings(options.Overrides);
        await adapter.ProvisionAsync(options.ProjectRoot, options.Headed, options.Signal).ConfigureAwait(false);
        // Two hosts of one target must never read each other's leases.
        var hostId = Guid.NewGuid().ToString("n");
        // The run's own environment (LaunchOptions.Env, RunOptions.Env, E2EFixture.RunEnvironment), or the process environment when it sets none,
        // as upstream's process.env.
        var environment = options.Env ?? WebEngineAdapter.ProcessEnvironment();
        if (options.LeasesPerAttempt)
        {
            if (options.MaxWorkers == 0)
            {
                return new EnginePrepareResult<WebResource>();
            }

            // Each attempt's worker leases when its attempt opens; the run's finish sweeps what a release it could not make left open.
            if (adapter.LeasesBrowsers)
            {
                adapter.TrackPerAttemptLeases(options.TargetName);
            }

            return new EnginePrepareResult<WebResource>
            {
                Workers =
                [
                    // It carries no environment: a later attempt on a kept engine is handed this same entry, and leases with its own.
                    new WebResource(options.RunId, options.TargetName, 0, 1)
                    {
                        HostId = hostId,
                        LeasesPerAttempt = true,
                        ReservedResources = options.ReservedResources,
                    },
                ],
                Dispose = adapter.LeasesBrowsers
                    ? dispose =>
                        adapter.FinishAsync(
                            new EngineFinishInfo
                            {
                                RunId = options.RunId,
                                TargetName = options.TargetName,
                                HostId = hostId,
                                Env = environment,
                                CleanupTimeout = dispose.Timeout ?? E2EDefaults.CleanupTimeout,
                                Log = line => options.OnEvent(new EngineEvent.Notice(line)),
                                Signal = dispose.Signal,
                            },
                            dispose.Signal
                        )
                    : null,
            };
        }

        var prepared = await adapter
            .PrepareForDefinitionAsync(
                new EnginePrepareInfo
                {
                    RunId = options.RunId,
                    TargetName = options.TargetName,
                    HostId = hostId,
                    ProjectRoot = options.ProjectRoot,
                    Slots = options.MaxWorkers,
                    Env = environment,
                    App = options.App,
                    Headed = options.Headed,
                    Log = line => options.OnEvent(new EngineEvent.Notice(line)),
                    Signal = options.Signal,
                    ReservedResources = options.ReservedResources,
                    Overrides = options.Overrides,
                },
                options.Signal
            )
            .ConfigureAwait(false);
        // A target with no worker slots leased nothing, so it has nothing to hand over or release, as upstream's prepareLeases.
        if (!adapter.LeasesBrowsers || options.MaxWorkers == 0)
        {
            return new EnginePrepareResult<WebResource>();
        }

        var workerEnvironment = new Dictionary<string, string?>(environment, StringComparer.Ordinal);
        var declared = adapter.PreparedLeases(options.TargetName);
        var slots = prepared.Limit is { } limit ? Math.Min(limit, options.MaxWorkers) : options.MaxWorkers;
        return new EnginePrepareResult<WebResource>
        {
            Workers =
            [
                .. Enumerable
                    .Range(0, slots)
                    .Select(slot => new WebResource(options.RunId, options.TargetName, slot, options.MaxWorkers)
                    {
                        HostId = hostId,
                        Env = workerEnvironment,
                        Lease = slot < declared.Count ? declared[slot] : null,
                    }),
            ],
            ReservedResources = prepared.ReservedResources,
            Limit = prepared.Limit,
            Dispose = dispose =>
                adapter.FinishAsync(
                    new EngineFinishInfo
                    {
                        RunId = options.RunId,
                        TargetName = options.TargetName,
                        HostId = hostId,
                        Env = environment,
                        CleanupTimeout = dispose.Timeout ?? E2EDefaults.CleanupTimeout,
                        Log = line => options.OnEvent(new EngineEvent.Notice(line)),
                        Signal = dispose.Signal,
                    },
                    dispose.Signal
                ),
        };
    }

    /// <summary>What the web engine's <c>appIdentity</c> is of a web app's URL or service; null with neither. Upstream's <c>appIdentity</c> (<c>web/src/definition.ts</c>).</summary>
    internal static string? AppIdentityOf(string? url, string? service, string projectRoot)
    {
        if (service is not null)
        {
            return "service:" + service;
        }

        if (url is null)
        {
            return null;
        }

        var baseUrl = Urls.NormalizeBaseUrl(url);
        if (!Urls.IsFileBase(baseUrl))
        {
            return baseUrl.Origin + baseUrl.BasePath;
        }

        var filePath = Paths.PortableAppPath(new Uri(baseUrl.Href).LocalPath, projectRoot);
        return Path.IsPathRooted(filePath) ? baseUrl.Href : filePath;
    }

    /// <summary>
    /// Upstream's <c>authRedactions</c> (<c>web/src/definition.ts</c>), without the password, which core registers itself. The credential an <c>Authorization: Basic</c> header carries for <paramref name="username"/> and
    /// <paramref name="password"/>, base64 of <c>username:password</c> as Playwright encodes it, with and without
    /// its <c>=</c> padding: an echo may drop or escape the padding.
    /// </summary>
    internal static IReadOnlyList<string> AuthRedactions(string username, string password)
    {
        var encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes(username + ":" + password));
        var unpadded = encoded.TrimEnd('=');
        return unpadded == encoded ? [encoded] : [encoded, unpadded];
    }
}

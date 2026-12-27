// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.CompilerServices;
using E2E.Engine;
using E2E.Internal;
using SharedSecrets = System.Tuple<System.Collections.Generic.Dictionary<(string Name, string Value), int[]>, int[]>;

namespace E2E;

/// <summary>What one live session knows about secrets: the values to redact.</summary>
internal static class Secrecy
{
    private const int Owners = 0;
    private const int Permanent = 1;
    private const int Revision = 0;
    private const int Hosts = 1;

    private static readonly ConditionalWeakTable<object, StaticLedger> StaticLedgers = new();
    private static readonly Lock ProcessGate = new();
    private static readonly List<(string Name, string Value)> ProcessValues = [];
    private static readonly HashSet<(string Name, string Value)> KnownProcessValues = [];
    private static Redactor s_processRedactor = Redactor.None;
    private static Combined? s_combined;

    // The process redactor joined with the shared values and provider keys it was built from.
    private sealed record Combined(
        Redactor Ledger,
        int Revision,
        IReadOnlyList<(string Name, string Value)> Keys,
        Redactor Redactor
    );

    private static int s_errorRedactorInstalled;

    /// <summary>
    /// Shares the static values of <paramref name="secrets"/> with every session in the process from now on, and seeds the process ledger with
    /// them, so output before any session opens is covered too. What a run does with its config: the sessions of a <c>launch()</c> host a test
    /// opens redact its values. Upstream's <c>registerStaticSecrets</c> (<c>run/secrecy.ts</c>).
    /// </summary>
    public static void RegisterStaticSecrets(IEnumerable<Secret> secrets)
    {
        var list = secrets.ToList();
        SeedProcess(list);
        _ = Share(list.Select(secret => (secret.Name, secret.Value)), permanent: true);
    }

    /// <summary>Seeds the process ledger with the static values of <paramref name="secrets"/>, so an opening failure is redacted like any text. Upstream's <c>seedProcess</c>.</summary>
    internal static void SeedProcess(IEnumerable<Secret> secrets)
    {
        // Makes the process ledger the redactor a serialized error falls back to. Upstream's <c>setErrorRedactor(processSecrets.redact)</c>.
        if (Interlocked.Exchange(ref s_errorRedactorInstalled, 1) == 0)
        {
            _ = ErrorRedaction.Install(RedactError);
        }

        // A key exported since the process started, by a config file or a setup step.
        RegisterProviderKeys();

        lock (ProcessGate)
        {
            foreach (var secret in secrets)
            {
                if (KnownProcessValues.Add((secret.Name, secret.Value)))
                {
                    ProcessValues.Add((secret.Name, secret.Value));
                }
            }

            s_processRedactor = Redactor.For(ProcessValues);
        }
    }

    /// <summary>The process ledger keeps a value a session learned for good: text the process emits stays covered after the session is gone. Upstream's <c>processSecrets.register</c>.</summary>
    internal static void Learned(string name, string value)
    {
        lock (ProcessGate)
        {
            if (KnownProcessValues.Add((name, value)))
            {
                ProcessValues.Add((name, value));
                s_processRedactor = Redactor.For(ProcessValues);
            }
        }
    }

    /// <summary>The values the process ledger holds: the static values a config gave, and the values sessions learned.</summary>
    internal static IReadOnlyList<(string Name, string Value)> ProcessEntries()
    {
        lock (ProcessGate)
        {
            return [.. ProcessValues];
        }
    }

    /// <summary>Replaces the process's known secret values in <paramref name="text"/>. Upstream's <c>processSecrets.redact</c> (<c>run/secrecy.ts</c>).</summary>
    internal static string Redact(string text) => CurrentRedactor().Redact(text);

    /// <summary>The redactor over what the process knows now, as a stream redacts with it (upstream's <c>processSecrets</c>).</summary>
    internal static Redactor CurrentRedactor()
    {
        Redactor redactor;
        (string Name, string Value)[] own;
        lock (ProcessGate)
        {
            redactor = s_processRedactor;
            own = [.. ProcessValues];
        }

        // The process ledger redacts what the sessions beside it share too, without holding it.
        // The revision is read before the values: a share in between then makes the next call build again.
        var revision = BesideRevision;
        var besides = Beside();
        var keys = ProviderKeys();
        if (besides.Count == 0 && keys.Count == 0)
        {
            return redactor;
        }

        // Kept until a value changes: a stream asks on every write.
        if (
            Volatile.Read(ref s_combined) is { } built
            && ReferenceEquals(built.Ledger, redactor)
            && built.Revision == revision
            && built.Keys.SequenceEqual(keys)
        )
        {
            return built.Redactor;
        }

        built = new Combined(
            redactor,
            revision,
            [.. keys],
            Redactor.For(own.Concat(besides).Distinct().ToArray(), keys)
        );
        Volatile.Write(ref s_combined, built);
        return built.Redactor;
    }

    /// <summary>
    /// Whether pixels leave an engine session: the engine masked at least as many regions as the secure nodes it observed. Pixels that are
    /// not leave no session, whoever asked for them. Upstream's <c>pixelsProvenMasked</c>.
    /// </summary>
    public static bool PixelsProvenMasked(ObservationRedaction redaction) =>
        redaction.MaskedRegionCount >= redaction.SecureNodeCount;

    /// <summary>
    /// A ledger of the static values of <paramref name="secrets"/> alone, built once per list. What text produced before any session
    /// exists is redacted with: every process resolving the same config redacts it alike. A provider-backed value is not known yet and is
    /// not in it. Shared, so it is handed out read-only. Upstream's <c>staticSecretLedger</c>.
    /// </summary>
    public static StaticLedger StaticSecretLedger(IReadOnlyList<Secret> secrets) =>
        StaticLedgers.GetValue(secrets, static list => new StaticLedger([
            .. ((IReadOnlyList<Secret>)list)
                .Where(secret => secret.Provider is null)
                .Select(secret => (secret.Name, secret.Value)),
        ]));

    /// <summary><see cref="StaticSecretLedger(IReadOnlyList{Secret})"/> over a run's resolved values; a provider-backed secret holds no value there and is left out.</summary>
    public static StaticLedger StaticSecretLedger(IReadOnlyList<(string Name, string Value)> secrets) =>
        StaticLedgers.GetValue(secrets, static list => new StaticLedger([
            .. ((IReadOnlyList<(string Name, string Value)>)list).Where(entry => entry.Value.Length > 0),
        ]));

    private static readonly ConditionalWeakTable<object, StaticOutputLedgerState> StaticOutputLedgers = new();

    /// <summary>
    /// <see cref="StaticSecretLedger(IReadOnlyList{Secret})"/> with the provider keys this process knows beside it, for text only this
    /// process writes: a test filter's note, what a reporter redacts, a change brief. Never for a title or anything else a test's id is made
    /// of: the runner and a worker need not know the same keys, and a name they redact differently is a test neither finds. Built once per
    /// list. Upstream's <c>staticOutputLedger</c>.
    /// </summary>
    public static OutputLedger StaticOutputLedger(IReadOnlyList<Secret> secrets) =>
        OutputLedgerOf(secrets, static list =>
            [.. list.Where(secret => secret.Provider is null).Select(secret => (secret.Name, secret.Value))]
        );

    /// <summary><see cref="StaticOutputLedger(IReadOnlyList{Secret})"/> over a run's resolved values.</summary>
    public static OutputLedger StaticOutputLedger(IReadOnlyList<(string Name, string Value)> secrets) =>
        OutputLedgerOf(secrets, static list => [.. list.Where(entry => entry.Value.Length > 0)]);

    private static OutputLedger OutputLedgerOf<T>(
        IReadOnlyList<T> secrets,
        Func<IReadOnlyList<T>, IReadOnlyList<(string Name, string Value)>> entries
    )
    {
        var state = StaticOutputLedgers.GetValue(secrets, list => new StaticOutputLedgerState(
            entries((IReadOnlyList<T>)list)
        ));

        // A key exported since the process started, by a config file or a setup step.
        RegisterProviderKeys();
        return new OutputLedger(state);
    }

    /// <summary>
    /// Every secret value one session may have seen: the session's <see cref="AttemptScope"/>, seeded with the static secret values known up
    /// front; provider-backed values join as they resolve. Its values are shared with the sessions open beside it until
    /// <see cref="AttemptScope.ReleaseSessionLedger"/>, and it redacts theirs. Upstream's <c>sessionLedger</c>.
    /// </summary>
    public static AttemptScope SessionLedger(AttemptScope session, IReadOnlyList<Secret> secrets)
    {
        // A key exported since the process started, by a config file or a setup step.
        RegisterProviderKeys();
        foreach (var (name, value) in StaticSecretLedger(secrets).Entries())
        {
            session.Register(name, value);
        }

        return session;
    }

    /// <summary><see cref="SessionLedger(AttemptScope, IReadOnlyList{Secret})"/> over a run's resolved static values.</summary>
    public static AttemptScope SessionLedger(AttemptScope session, IReadOnlyList<(string Name, string Value)> secrets)
    {
        // A key exported since the process started, by a config file or a setup step.
        RegisterProviderKeys();
        foreach (var (name, value) in StaticSecretLedger(secrets).Entries())
        {
            session.Register(name, value);
        }

        return session;
    }

    /// <summary>
    /// Redacts <paramref name="text"/> with every value <paramref name="session"/> has seen, or with the process ledger while no session is
    /// open yet. Upstream's <c>redactForSession</c>.
    /// </summary>
    public static string RedactForSession(AttemptScope? session, IReadOnlyList<Secret> secrets, string text) =>
        session is null ? Secrecy.Redact(text) : SessionLedger(session, secrets).Redactor.Redact(text);

    /// <summary>
    /// The values a session envelope carries: the provider-resolved values the session learned, which the consumer's session cannot learn
    /// again on its own. Static config values are left out; every session registers those itself. Upstream's <c>carriedSecrets</c>.
    /// </summary>
    public static IReadOnlyList<(string Name, string Value)> CarriedSecrets(
        AttemptScope ledger,
        IReadOnlyList<(string Name, string Value)> secrets
    ) => [.. ledger.Entries().Where(entry => !secrets.Contains(entry))];

    /// <summary><see cref="CarriedSecrets(AttemptScope, IReadOnlyList{ValueTuple{string, string}})"/> against the config's <see cref="Secret"/> list.</summary>
    public static IReadOnlyList<(string Name, string Value)> CarriedSecrets(
        AttemptScope ledger,
        IReadOnlyList<Secret> secrets
    ) => CarriedSecrets(ledger, StaticSecretLedger(secrets).Entries());

    /// <summary>Seeds a restored session's ledger with what the saving session knew, so a value the restored state echoes back is still redacted. Upstream's <c>adoptSecrets</c>.</summary>
    public static void AdoptSecrets(AttemptScope ledger, IEnumerable<(string Name, string Value)> saved)
    {
        foreach (var (name, value) in saved)
        {
            ledger.Register(name, value);
        }
    }

    /// <summary>The read-only ledger <see cref="StaticSecretLedger(IReadOnlyList{Secret})"/> hands out: upstream's <c>Pick&lt;SecretLedger, 'redact' | 'entries' | 'redactFragments'&gt;</c>.</summary>
    internal sealed class StaticLedger(IReadOnlyList<(string Name, string Value)> entries)
    {
        private readonly Redactor _redactor = Redactor.For(entries);

        public string Redact(string text) => _redactor.Redact(text);

        public string RedactFragments(string text) => _redactor.RedactFragments(text);

        public IReadOnlyList<(string Name, string Value)> Entries() => entries;
    }

    /// <summary>The cached state of a <see cref="StaticOutputLedger(IReadOnlyList{Secret})"/>: its values and the redactor over them and the provider keys known when it last looked.</summary>
    internal sealed class StaticOutputLedgerState(IReadOnlyList<(string Name, string Value)> entries)
    {
        private readonly object _gate = new();
        private Redactor? _redactor;
        private int _keys = -1;

        public Redactor Current()
        {
            var keys = ProviderKeys();
            lock (_gate)
            {
                // A provider key is only ever added, so how many there are says when they changed.
                if (_redactor is null || keys.Count != _keys)
                {
                    _redactor = Redactor.For(entries, keys);
                    _keys = keys.Count;
                }

                return _redactor;
            }
        }
    }

    /// <summary>The read-only ledger <see cref="StaticOutputLedger(IReadOnlyList{Secret})"/> hands out: upstream's <c>Pick&lt;SecretLedger, 'redact' | 'redactFragments'&gt;</c>.</summary>
    internal sealed class OutputLedger(StaticOutputLedgerState state)
    {
        public string Redact(string text) => state.Current().Redact(text);

        public string RedactFragments(string text) => state.Current().RedactFragments(text);
    }

    private static readonly RealmSlot<SharedSecrets> SharedSlot = new(Brands.SharedSecretsBrand);

    /// <summary>
    /// What the sessions in one process share, held in a process-wide slot and not in a static: a host can load a second copy of this
    /// assembly (a plugin in its own load context), and a host of one copy must still reach the sessions of the other. Plain framework
    /// data, so two copies, even two versions, agree on its shape. Upstream's <c>SharedSecrets</c>. The tuple is, in order: every value
    /// shared now, by name and value, with its counts (<c>[owners, permanent]</c>), and the counters (<c>[revision, hosts]</c>), where
    /// <c>hosts</c> is the hosts open now (<see cref="ShareLaunchSecrets(IReadOnlyList{Secret})"/>). A session's learned values are visible beside it only while
    /// one is: upstream runs one test at a time in a worker, so the sessions beside a test's are the ones it opened, where a .NET test
    /// framework runs tests side by side in one process and one test must not redact another's values. Its dictionary is the lock.
    /// </summary>
    private static SharedSecrets Shared()
    {
        lock (RealmSlot<SharedSecrets>.Gate)
        {
            var state = SharedSlot.Get();
            if (state is null)
            {
                state = Tuple.Create(new Dictionary<(string Name, string Value), int[]>(), new int[2]);
                SharedSlot.Set(state);
            }

            return state;
        }
    }

    /// <summary>
    /// Counts the times a value appeared or disappeared; one more owner of a value already shared changes nothing. Upstream's
    /// <c>SecretsBeside.revision</c>.
    /// </summary>
    public static int BesideRevision
    {
        get
        {
            var state = Shared();
            int shared;
            lock (state.Item1)
            {
                shared = state.Item2[Revision];
            }

            // A provider key is only ever added, so how many there are says when they changed.
            var keys = ProviderKeyState();
            lock (keys.Item1)
            {
                return shared + keys.Item1.Count;
            }
        }
    }

    /// <summary>
    /// The variables a model provider or a coding agent reads its key from. A closed list, not a pattern over names: a value redacted
    /// from every report must be one the run is known to sign in with. Upstream's <c>PROVIDER_KEY_VARIABLES</c>.
    /// </summary>
    internal static readonly string[] ProviderKeyVariables =
    [
        "AIHUBMIX_API_KEY",
        "AIMLAPI_API_KEY",
        "AI_GATEWAY_API_KEY",
        "ALIBABA_API_KEY",
        "ANTHROPIC_API_KEY",
        "ANTHROPIC_AUTH_TOKEN",
        "ANTHROPIC_AWS_API_KEY",
        "AWS_BEARER_TOKEN_BEDROCK",
        "AZURE_API_KEY",
        "BASETEN_API_KEY",
        "CENCORI_API_KEY",
        "CEREBRAS_API_KEY",
        "CHEAPER_INFERENCE_API_KEY",
        "CLARIFAI_PAT",
        "CLAUDE_CODE_OAUTH_TOKEN",
        "CODEX_API_KEY",
        "COHERE_API_KEY",
        "CRUSOE_API_KEY",
        "DEEPINFRA_API_KEY",
        "DEEPSEEK_API_KEY",
        "FIREWORKS_API_KEY",
        "FRIENDLI_TOKEN",
        "GEMINI_API_KEY",
        "GMI_CLOUD_APIKEY",
        "GOOGLE_GENERATIVE_AI_API_KEY",
        "GROQ_API_KEY",
        "HELICONE_API_KEY",
        "HUGGINGFACE_API_KEY",
        "INFERENCE_KEY",
        "INTERFAZE_API_KEY",
        "LLM_API_KEY",
        "MINIMAX_API_KEY",
        "MISTRAL_API_KEY",
        "MODELRUSH_API_KEY",
        "MOONSHOT_API_KEY",
        "NEARAI_API_KEY",
        "NEON_AI_GATEWAY_TOKEN",
        "NIM_API_KEY",
        "OLLM_API_KEY",
        "OPENAI_API_KEY",
        "OPENCODE_API_KEY",
        "OPENROUTER_API_KEY",
        "RUNPOD_API_KEY",
        "SAMBANOVA_API_KEY",
        "TELNYX_API_KEY",
        "TOGETHER_API_KEY",
        "VERCEL_OIDC_TOKEN",
        "WINDSURF_API_KEY",
        "XAI_API_KEY",
        "ZAI_API_KEY",
        "ZHIPU_API_KEY",
    ];

    /// <summary>The fewest characters a provider key may have to be redacted; a local model server takes any short placeholder. Upstream's <c>MIN_PROVIDER_KEY_LENGTH</c>.</summary>
    private const int MinProviderKeyLength = 20;

    /// <summary>The most characters a provider key may have to be redacted. Upstream's <c>MAX_PROVIDER_KEY_LENGTH</c>.</summary>
    private const int MaxProviderKeyLength = 8192;

    private static readonly RealmSlot<
        Tuple<Dictionary<(string Name, string Value), bool>, HashSet<(string Name, string Value)>>
    > ProviderKeySlot = new("e2e.providerKeys.v1");

    /// <summary>
    /// The provider keys this process knows, for as long as it lives, and the ones no pattern could be built for. Upstream's
    /// <c>providerKeys</c>. The values dictionary is the lock.
    /// </summary>
    private static Tuple<
        Dictionary<(string Name, string Value), bool>,
        HashSet<(string Name, string Value)>
    > ProviderKeyState()
    {
        lock (RealmSlot<SharedSecrets>.Gate)
        {
            var state = ProviderKeySlot.Get();
            if (state is null)
            {
                state = Tuple.Create(
                    new Dictionary<(string Name, string Value), bool>(),
                    new HashSet<(string Name, string Value)>()
                );
                ProviderKeySlot.Set(state);
            }

            return state;
        }
    }

    /// <summary>
    /// Makes every ledger in the process redact <paramref name="value"/> as <c>&lt;secret:name&gt;</c> from now on: a key a model
    /// provider or an agent signs in with, which is not a secret of the app. Trimmed, as a provider reads it. A value shorter than 20 or
    /// longer than 8192 characters is left alone, as is a null one (an unset variable). Upstream's <c>registerProviderKey</c>.
    /// </summary>
    public static void RegisterProviderKey(string name, string? value)
    {
        if (!ProviderKeyName.IsMatch(name))
        {
            throw new ArgumentException(
                "RegisterProviderKey: the name "
                    + JsonQuote.Of(name)
                    + " must be letters, digits, \"_\", \".\", or \"-\"",
                nameof(name)
            );
        }

        RegisterKey(name, value);
    }

    private static readonly System.Text.RegularExpressions.Regex ProviderKeyName = new(
        @"\A[A-Za-z0-9_.-]+\z",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(2)
    );

    /// <summary><see cref="RegisterProviderKey"/> for a name this class wrote itself.</summary>
    private static void RegisterKey(string name, string? value)
    {
        if (value is null)
        {
            return;
        }

        var key = value.Trim();
        var length = ConfigSecrets.SecretLength(key);
        if (length < MinProviderKeyLength || length > MaxProviderKeyLength)
        {
            return;
        }

        var state = ProviderKeyState();
        lock (state.Item1)
        {
            // Known already; building a pattern again for every look at the environment would cost each of them.
            if (state.Item1.ContainsKey((name, key)) || state.Item2.Contains((name, key)))
            {
                return;
            }

            try
            {
                // Alone first: a value no pattern can hold would stop every ledger in the process.
                _ = Redactor.For([(name, key)]);
            }
#pragma warning disable CA1031 // A value no pattern can be built for is not redacted, as upstream.
            catch (Exception)
#pragma warning restore CA1031
            {
                state.Item2.Add((name, key));
                return;
            }

            state.Item1[(name, key)] = true;
        }
    }

    /// <summary>Registers the provider keys <paramref name="env"/> holds, under their variable names; the process environment when it is null (upstream's <c>options.env ?? process.env</c>). Upstream's <c>registerProviderKeys</c>.</summary>
    public static void RegisterProviderKeys(IReadOnlyDictionary<string, string?>? env)
    {
        if (env is null)
        {
            RegisterProviderKeys();
            return;
        }

        foreach (var name in ProviderKeyVariables)
        {
            RegisterKey(name, env.GetValueOrDefault(name));
        }
    }

    /// <summary><see cref="RegisterProviderKeys(IReadOnlyDictionary{string, string?})"/> over the process environment (upstream's <c>process.env</c>).</summary>
    public static void RegisterProviderKeys()
    {
        foreach (var name in ProviderKeyVariables)
        {
            RegisterKey(name, Environment.GetEnvironmentVariable(name));
        }
    }

    /// <summary>Every provider key known now. Upstream's <c>SecretsBeside.providerKeys</c>.</summary>
    public static IReadOnlyList<(string Name, string Value)> ProviderKeys()
    {
        var state = ProviderKeyState();
        lock (state.Item1)
        {
            return [.. state.Item1.Keys];
        }
    }

    /// <summary><paramref name="text"/> with every provider key known now replaced by its marker. Upstream's <c>redactProviderKeys</c>.</summary>
    public static string RedactProviderKeys(string text) => Redactor.For([], ProviderKeys()).Redact(text);

    /// <summary>
    /// <paramref name="text"/> with the secrets of the process ledger (<c>processSecrets.redact</c>) and every provider key known now
    /// replaced by their markers; a key set in the environment since anything last looked is registered first. Upstream's <c>redactError</c>.
    /// </summary>
    public static string RedactError(string text)
    {
        RegisterProviderKeys();
        return Secrecy.Redact(text);
    }

    /// <summary>Every value shared now. Upstream's <c>SecretsBeside.values</c>.</summary>
    public static IReadOnlyList<(string Name, string Value)> Beside()
    {
        var state = Shared();
        lock (state.Item1)
        {
            return
            [
                .. state
                    .Item1.Where(pair => pair.Value[Permanent] > 0 || state.Item2[Hosts] > 0)
                    .Select(pair => pair.Key),
            ];
        }
    }

    /// <summary>
    /// Shares static values up front and values learned by any context until the returned action is called, which the last context of a launch
    /// does as it closes. The app can still show a code a closed sibling filled. Only the values need to outlive the session that learned them.
    /// Upstream's <c>shareLaunchSecrets</c>.
    /// </summary>
    public static Action ShareLaunchSecrets(IReadOnlyList<Secret> secrets) => ShareLaunchSecrets(secrets, out _);

    /// <summary>
    /// <see cref="ShareLaunchSecrets(IReadOnlyList{Secret})"/>, also handing out the share the launch's sessions learn through (upstream finds it by the
    /// secrets map in <c>sessionLedger</c>). Only the launch withdraws it. .NET-only: the port passes it to each session in
    /// <c>E2ESessionOptions.LaunchSharing</c> instead of a lookup.
    /// </summary>
    public static Action ShareLaunchSecrets(IReadOnlyList<Secret> secrets, out Sharing sharing)
    {
        Secrecy.SeedProcess(secrets);
        var owner = Share(secrets.Select(secret => (secret.Name, secret.Value)));
        // Only the launch can withdraw: a session that shares through it never does. A late provider still sees the withdrawn owner after teardown.
        sharing = owner;
        var state = Shared();
        lock (state.Item1)
        {
            if (state.Item2[Hosts]++ == 0)
            {
                state.Item2[Revision]++;
            }
        }

        var withdrawn = 0;
        return () =>
        {
            if (Interlocked.Exchange(ref withdrawn, 1) != 0)
            {
                return;
            }

            owner.Withdraw();
            lock (state.Item1)
            {
                if (--state.Item2[Hosts] == 0)
                {
                    state.Item2[Revision]++;
                }
            }
        };
    }

    /// <summary>Shares <paramref name="entries"/> with every redactor in the process, on behalf of one owner. Upstream's <c>share</c>.</summary>
    public static Sharing Share(IEnumerable<(string Name, string Value)> entries, bool permanent = false)
    {
        var sharing = new Sharing(permanent);
        foreach (var (name, value) in entries)
        {
            sharing.Add(name, value);
        }

        return sharing;
    }

    /// <summary>
    /// Whether the ledger knows any value worth looking for in a text download. App secrets may come from a session beside this one. A
    /// provider key can reach the app through <c>inheritEnv</c> and matches only whole. Upstream's <c>redactsDownloads</c>; the port has
    /// no <c>SessionSecrecy</c>, so it takes the ledger alone.
    /// </summary>
    public static bool RedactsDownloads(Redactor ledger) => ledger.RedactsAnything;

    /// <summary>
    /// The plaintext of one secret an engine option carries, a provider's value computed fresh. The value joins <paramref name="ledger"/>
    /// before it is returned, so it is redacted from the moment it exists, whoever it is handed to. Upstream's <c>resolveSecretValue</c>.
    /// </summary>
    public static async Task<string> ResolveSecretValueAsync(
        Secret secret,
        ICollection<(string Name, string Value)> ledger,
        CancellationToken cancellationToken
    )
    {
        var resolved = await secret.ResolveAsync(cancellationToken).ConfigureAwait(false);
        Register(ledger, resolved.Name, resolved.Value);

        // The process ledger learns it too, so an error that leaves before any session ledger covers it is redacted (upstream's learn).
        Secrecy.Learned(resolved.Name, resolved.Value);
        return resolved.Value;
    }

    /// <summary>
    /// Registers the forms an engine derived from one resolved secret (the base64 basic-auth credential) under the
    /// secret's name in <paramref name="ledger"/>, so what the app sees in place of the value is redacted wherever the
    /// value is. Registered before the engine hands a form to the app, since the resolve that computes them has not returned yet.
    /// </summary>
    public static void RegisterDerivedSecrets(
        string name,
        IEnumerable<string> derived,
        ICollection<(string Name, string Value)> ledger
    )
    {
        foreach (var value in derived.Where(value => value.Length > 0))
        {
            Register(ledger, name, value);
        }
    }

    /// <summary>The forms <paramref name="options"/> derives from <paramref name="plaintext"/>, from its synchronous and asynchronous callbacks alike.</summary>
    public static async Task<IReadOnlyList<string>> DeriveAsync(ResolveSecretOptions? options, string plaintext)
    {
        List<string> forms = [];
        if (options?.Derived is { } derive)
        {
            forms.AddRange(derive(plaintext));
        }

        if (options?.DerivedAsync is { } deriveAsync)
        {
            forms.AddRange(await deriveAsync(plaintext).ConfigureAwait(false));
        }

        return forms;
    }

    private static void Register(ICollection<(string Name, string Value)> ledger, string name, string value)
    {
        if (!ledger.Contains((name, value)))
        {
            ledger.Add((name, value));
        }
    }

    /// <summary>One owner's share of values: more are added as it learns them, and all leave when it withdraws. Upstream's <c>Sharing</c>.</summary>
    internal sealed class Sharing(bool permanent = false)
    {
        private readonly HashSet<(string Name, string Value)> _mine = [];
        private readonly SharedSecrets _state = Shared();
        private bool _withdrawn;

        public void Add(string name, string value)
        {
            lock (_state.Item1)
            {
                // Withdrawal is terminal: a secret provider that resolves after close must not repopulate shared secrets.
                if (_withdrawn || !_mine.Add((name, value)))
                {
                    return;
                }

                if (_state.Item1.TryGetValue((name, value), out var held))
                {
                    held[Owners]++;
                    if (permanent && held[Permanent]++ == 0 && _state.Item2[Hosts] == 0)
                    {
                        _state.Item2[Revision]++;
                    }

                    return;
                }

                _state.Item1[(name, value)] = [1, permanent ? 1 : 0];
                if (permanent || _state.Item2[Hosts] > 0)
                {
                    _state.Item2[Revision]++;
                }
            }
        }

        public void Withdraw()
        {
            lock (_state.Item1)
            {
                _withdrawn = true;
                foreach (var key in _mine)
                {
                    if (!_state.Item1.TryGetValue(key, out var held))
                    {
                        continue;
                    }

                    held[Owners]--;
                    if (permanent)
                    {
                        held[Permanent]--;
                    }

                    if (held[Owners] > 0)
                    {
                        continue;
                    }

                    _state.Item1.Remove(key);
                    _state.Item2[Revision]++;
                }

                _mine.Clear();
            }
        }
    }
}

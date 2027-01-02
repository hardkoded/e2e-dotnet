// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Internal;

namespace E2E.Cli;

/// <summary>How <c>e2e init</c> ended (upstream's <c>InitResult</c>).</summary>
internal enum InitResult
{
    /// <summary>The project was scaffolded.</summary>
    Scaffolded,

    /// <summary>The scaffold was written and the dependencies could not be restored.</summary>
    InstallFailed,

    /// <summary>The example could not be downloaded.</summary>
    ExampleFailed,

    /// <summary>The user left a question or declined the plan; nothing was written.</summary>
    Cancelled,

    /// <summary>The run asked for answers it cannot get without <c>--yes</c>.</summary>
    NotInteractive,

    /// <summary>The directory, a config, or the bundled skill could not be used.</summary>
    InvalidProject,

    /// <summary>Everything init writes was already there.</summary>
    AlreadyInitialized,
}

/// <summary>The answers given as flags (upstream's <c>InitOptions</c>); each one skips its default, and an omitted one takes the <c>--yes</c> default.</summary>
internal sealed record InitOptions
{
    public bool Yes { get; init; }

    /// <summary>
    /// Whether prompts can be answered. The CLI passes its terminal state; a non-interactive run without <c>--yes</c> stops
    /// before asking anything, since a prompt nobody can answer would otherwise wait forever. Unset, it can.
    /// </summary>
    public bool? Interactive { get; init; }

    /// <summary>The directory argument as the user typed it, when the root was chosen from one; the closing <c>Next:</c> line then starts with <c>cd</c> into it.</summary>
    public string? Directory { get; init; }

    /// <summary>Engines for a new config; empty for a config with the default target.</summary>
    public IReadOnlyList<string>? Engines { get; init; }

    /// <summary>A gateway id, or <c>none</c>.</summary>
    public string? Gateway { get; init; }

    /// <summary>The base URL for the <c>openai-compatible</c> gateway.</summary>
    public string? Endpoint { get; init; }

    /// <summary>The model id for a gateway that takes one; its default otherwise.</summary>
    public string? Model { get; init; }

    public IReadOnlyList<string>? Skills { get; init; }

    public IReadOnlyList<string>? Mcp { get; init; }

    /// <summary>
    /// The CI pipeline to write, one job per platform; <c>none</c> writes none. Not asked when the project has no engine or
    /// e2e already runs in CI, and <c>--yes</c> alone writes none, since a pipeline runs on the next push.
    /// </summary>
    public string? Ci { get; init; }

    /// <summary>An <c>samples/</c> folder name to copy into the directory first; the wizard then runs on the example's project with its config and tests as they are.</summary>
    public string? Example { get; init; }

    /// <summary>Whether to restore the packages after scaffolding; unset, it asks, and <c>--yes</c> takes no.</summary>
    public bool? Install { get; init; }

    /// <summary>.NET-only: the test framework of a new project (<c>nunit</c>, <c>xunit</c>, or <c>tunit</c>); unset, the framework an existing project uses, else NUnit.</summary>
    public string? Framework { get; init; }

    /// <summary>Test seam (.NET-only): runs the restore in a directory and returns its exit code, in place of mocking <c>spawnSync</c>.</summary>
    public Func<string, CancellationToken, Task<int>>? RunInstall { get; init; }

    /// <summary>Test seam (.NET-only): the handler that answers the example download, in place of stubbing <c>fetch</c>.</summary>
    public HttpMessageHandler? ExampleHandler { get; init; }

    /// <summary>.NET-only test seam: the handler that serves a gateway's model listing, in place of the network.</summary>
    public HttpMessageHandler? ModelsHandler { get; init; }

    /// <summary>.NET-only: where the questions are asked, in place of <c>@clack/prompts</c>. Unset, they are asked on the console.</summary>
    internal IInitPrompts? Prompts { get; init; }

    /// <summary>Test seam (.NET-only): the bundled skill, in place of <see cref="Skill.ReadFiles"/>.</summary>
    public Func<IReadOnlyList<SkillFile>>? ReadSkillFiles { get; init; }

    /// <summary>
    /// The e2e command the caller runs once init has scaffolded, as words, such as <c>["e2e", "explore", "Check the cart"]</c>.
    /// The closing <c>Next:</c> line ends with it in place of the test command. When no other step stands before it
    /// (dependencies restored, a model with its key or sign-in, an engine target on the user's app), init says it is starting it and returns <c>Ready</c>.
    /// </summary>
    public IReadOnlyList<string>? ContinueWith { get; init; }

    /// <summary>Test seam (.NET-only): the platform whose quoting <c>cd</c> uses, in place of this machine's.</summary>
    public bool? Windows { get; init; }

    /// <summary>.NET-only test seam: whether the host is macOS, which the iOS default and the desktop engine's warning depend on.</summary>
    public bool? Darwin { get; init; }
}

/// <summary>How init ended, with its exit code and what was chosen (upstream's <c>InitRunOutcome</c>); <c>Ready</c> is whether the caller's <c>ContinueWith</c> command can run now.</summary>
internal sealed record InitRunOutcome(
    int ExitCode,
    InitResult Result,
    bool Yes,
    bool ExistingConfig,
    string? Engine,
    string? Gateway,
    bool Skill,
    bool Mcp,
    string? Example = null,
    bool Install = false,
    string? Ci = null,
    bool Ready = false
);

/// <summary>
/// Upstream's <c>cli/init.ts</c>: non-destructive project scaffolding. Every question is answered from a flag, from
/// <c>--yes</c>, or by asking. The port writes <c>e2e.config.json</c> where upstream writes <c>e2e.config.ts</c>, a
/// <c>.csproj</c> and <c>ExampleTests.cs</c> where it writes <c>package.json</c> and <c>tests/example.e2e.ts</c>, and
/// restores packages with <c>dotnet restore</c> where it installs. Every question is asked before the first write, and
/// existing config and test files are never touched. The agent skill and MCP registration are offered once; later runs refresh
/// the locations that exist, and <c>--skills</c> or <c>--mcp</c> replaces that set with exactly the ones it names. Nothing is
/// written through a symlink unless the user agrees to replace it. With <c>Example</c>, the sample is downloaded into an empty
/// directory before the first prompt and removed again when the wizard is cancelled.
/// </summary>
internal static partial class Init
{
    private static readonly string[] GitignoreEntries =
    [
        "bin/",
        "obj/",
        ".e2e/results/",
        ".e2e/cache/",
        ".e2e/report.json",
        ".e2e/ai-trace-*.json",
        ".e2e/videos/",
    ];

    private static readonly UTF8Encoding Utf8 = new(false);

    /// <summary>.NET-only: how long <c>dotnet restore</c> may run before init kills it.</summary>
    private static readonly TimeSpan RestoreTimeout = TimeSpan.FromMinutes(10);

    /// <summary>The exit code <see cref="RestoreAsync"/> reports for a restore it killed after <see cref="RestoreTimeout"/> (the code of <c>timeout</c>).</summary>
    private const int RestoreTimedOut = 124;

    /// <summary>The URL the example explores when <c>APP_URL</c> is unset (.NET-only constant for upstream's repeated literal).</summary>
    private const string DefaultAppUrl = "http://localhost:3000";

    /// <summary>A file the run will write: a project, the config, or a test (upstream's <c>files</c> entries).</summary>
    private sealed record PlannedFile(string Relative, string Content, bool Existing);

    /// <summary>Runs <c>e2e init</c> in <paramref name="root"/>, writing its report to <paramref name="output"/>.</summary>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> stopped the restore.</exception>
    public static async Task<InitRunOutcome> RunAsync(
        string root,
        InitOptions options,
        TextWriter output,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(options);
        var copied = new StrongBox<ExampleCopy?>();
        try
        {
            return await RunCoreAsync(root, options, output, copied, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception) when (copied.Value is not null && !cancellationToken.IsCancellationRequested)
        {
            // A failure after the copy leaves no half-written example behind.
            copied.Value.Remove();
            throw;
        }
    }

    private static async Task<InitRunOutcome> RunCoreAsync(
        string root,
        InitOptions options,
        TextWriter output,
        StrongBox<ExampleCopy?> copied,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(output);
        var log = new InitLog(output);
        var prompts = options.Prompts ?? new ConsolePrompts(Console.In, output);
        log.Intro(options.Directory is null ? "e2e init" : "e2e init " + options.Directory);
        string? engineFact = null;
        string? gatewayFact = null;
        string? exampleFact = null;
        var existingConfig = false;
        var skillFact = false;
        var mcpFact = false;
        var installFact = false;
        string? ciFact = null;
        ExampleCopy? exampleCopy = null;
        InitRunOutcome Done(InitResult result, int exitCode, bool ready = false)
        {
            // An example copied before the prompts goes again when the run ends without writing its own files.
            if (result is not (InitResult.Scaffolded or InitResult.InstallFailed))
            {
                exampleCopy?.Remove();
            }

            return new(
                exitCode,
                result,
                options.Yes,
                existingConfig,
                engineFact,
                gatewayFact,
                skillFact,
                mcpFact,
                exampleFact,
                installFact,
                ciFact,
                ready
            );
        }

        InitRunOutcome Cancel() => Done(InitResult.Cancelled, log.Cancelled());

        if (options.Interactive == false && !options.Yes)
        {
            log.Error(
                "e2e init asks questions and needs an interactive terminal; run it from a terminal, or pass --yes to accept the defaults (the web engine, the Vercel AI Gateway) or --yes with flags such as --engine for other answers"
            );
            return Done(InitResult.NotInteractive, 2);
        }

        if (File.Exists(root))
        {
            log.Error((options.Directory ?? root) + " is a file, not a directory");
            return Done(InitResult.InvalidProject, 2);
        }

        var example = options.Example is null ? null : Examples.FindExample(options.Example);
        if (options.Example is not null && example is null)
        {
            log.Error("Unknown example " + options.Example);
            return Done(InitResult.InvalidProject, 2);
        }

        if (example is not null)
        {
            exampleFact = example.Id;
            if (!Examples.IsEmptyDirectory(root))
            {
                log.Error(
                    (options.Directory ?? root)
                        + " is not empty; --example needs a new or empty directory, such as e2e init my-app --example "
                        + example.Id
                );
                return Done(InitResult.InvalidProject, 2);
            }

            log.Info("Downloading the " + example.Id + " example from GitHub");
            var fellBack = (string?)null;
            try
            {
                exampleCopy = await Examples
                    .CopyExampleAsync(
                        example,
                        root,
                        new CopyOptions
                        {
                            OnFallback = tag => fellBack = tag,
                            Signal = cancellationToken,
                            Handler = options.ExampleHandler,
                        }
                    )
                    .ConfigureAwait(false);
                copied.Value = exampleCopy;
            }
            catch (ExampleCopyCancelled)
            {
                output.WriteLine("Cancelled; no changes were made");
                return Done(InitResult.Cancelled, 130);
            }
            catch (ExampleDownloadError cause)
            {
                log.Error(
                    "Could not download the "
                        + example.Id
                        + " example: "
                        + cause.Message
                        + "; check the connection and retry, or copy it from https://github.com/hardkoded/e2e-dotnet/tree/main/samples/"
                        + example.Id
                );
                return Done(InitResult.ExampleFailed, 2);
            }

            log.Success("Copied the " + example.Id + " example (" + exampleCopy.Ref + ")");
            if (fellBack is not null)
            {
                log.Warn("GitHub has no " + fellBack + " tag; used the samples on main");
            }
        }

        // The e2e project: the directory itself.
        var cwd = root;

        // A new project is made for the framework the flag names, else NUnit; an existing one keeps the framework it uses.
        var requested = options.Framework is null ? null : TestFrameworks.Get(options.Framework);
        PackageProject pkg;
        try
        {
            pkg = Package.ReadPackage(cwd, requested ?? TestFrameworks.Get(TestFrameworks.DefaultFrameworkId));
        }
        catch (InvalidOperationException cause)
        {
            log.Error(cause.Message);
            return Done(InitResult.InvalidProject, 2);
        }

        var detected = TestFrameworks.Detect(Package.DeclaredDependencies(pkg));
        if (requested is not null && detected is not null && requested.Id != detected.Id)
        {
            log.Error(
                $"{pkg.FileName} already uses {detected.Label}; --framework {requested.Id} would add a second test framework."
            );
            return Done(InitResult.InvalidProject, 2);
        }

        var framework = requested ?? detected ?? TestFrameworks.Get(TestFrameworks.DefaultFrameworkId);
        var bundledSkill = (options.ReadSkillFiles ?? Skill.ReadFiles)();
        if (bundledSkill.Count == 0)
        {
            log.Error(Skill.MissingSkillMessage);
            return Done(InitResult.InvalidProject, 2);
        }

        existingConfig = File.Exists(Path.Combine(cwd, E2EConfig.FileName));
        if (existingConfig && example is null)
        {
            log.Warn("Exists, not touching: " + E2EConfig.FileName);
        }

        var gitignorePath = Path.Combine(cwd, ".gitignore");
        var existingIgnore = File.Exists(gitignorePath) ? File.ReadAllText(gitignorePath) : "";
        var ignoreLines = Regex.Split(existingIgnore, "\r?\n");
        var missingIgnore = GitignoreEntries.Where(entry => !ignoreLines.Contains(entry)).ToList();

        // A flag answers its question, an earlier run's locations stand when no flag names others, --yes answers the rest, and a missing one is asked.
        var foundSkillDirs = AgentSkill.FindInstalledSkillDirs(cwd);
        var foundMcpFiles = McpConfig.FindRegisteredMcpFiles(cwd);
        IReadOnlyList<string>? givenSkills = options.Skills
            ?? (
                foundSkillDirs.Count > 0 ? foundSkillDirs
                : options.Yes ? [.. AgentSkill.SkillLocations.Select(location => location.Dir)]
                : null
            );
        IReadOnlyList<string>? givenMcp = options.Mcp
            ?? (
                foundMcpFiles.Count > 0 ? foundMcpFiles
                : options.Yes ? [.. McpConfig.McpLocations.Select(location => location.File)]
                : null
            );

        // Engine and model gateway are choices for a new config only; an existing config keeps its own.
        IReadOnlyList<string> engines = [];
        ScaffoldModel? model = null;
        ObservabilityPreset? observability = null;
        var configFlags = new List<string>();
        if (options.Engines is not null)
        {
            configFlags.Add("--engine");
        }

        if (options.Gateway is not null)
        {
            configFlags.Add("--gateway");
        }

        if (options.Endpoint is not null)
        {
            configFlags.Add("--endpoint");
        }

        if (options.Model is not null)
        {
            configFlags.Add("--model");
        }

        if (existingConfig && configFlags.Count > 0)
        {
            log.Warn(
                "Ignoring "
                    + string.Join(", ", configFlags)
                    + ": "
                    + E2EConfig.FileName
                    + " exists, and these apply to a new config only"
            );
        }

        if (!existingConfig)
        {
            var presets = Engines.GetEnginePresets(options.Darwin);
            var selected = options.Engines
                ?? (
                    options.Yes
                        ? Engines.DefaultEngineIds
                        : prompts.MultiSelect(
                            "Which engines?",
                            [.. presets.Select(preset => new PromptOption(preset.Id, preset.Label, preset.Hint))],
                            Engines.DefaultEngineIds
                        )
                );
            if (selected is null)
            {
                return Cancel();
            }

            if (selected.Count == 0)
            {
                log.Error(
                    "A new config needs at least one engine: pick one, or pass --engine with "
                        + string.Join(", ", presets.Select(preset => preset.Id))
                );
                return Done(InitResult.InvalidProject, 2);
            }

            if (selected.Count > 1)
            {
                // The flag refuses the same (Flags), and nothing is written yet.
                log.Error("the .NET port runs one target; choose one engine");
                return Done(InitResult.InvalidProject, 2);
            }

            // Preset order, whatever order they were toggled or typed in, so the config reads the same each time.
            engines = [.. presets.Select(preset => preset.Id).Where(selected.Contains)];
            foreach (var preset in presets.Where(preset => engines.Contains(preset.Id)))
            {
                if (preset.Host == "darwin" && !(options.Darwin ?? OperatingSystem.IsMacOS()))
                {
                    log.Warn(
                        preset.Label
                            + " does not run on this operating system: pick the other targets here with --target"
                    );
                }
            }

            var catalog = options.Yes
                ? null
                : await ModelChoice
                    .OfferedCatalogAsync(output, options.ModelsHandler, cancellationToken)
                    .ConfigureAwait(false);
            if (catalog is null && !options.Yes)
            {
                return Cancel();
            }

            var chosen = await ModelChoice
                .ChooseModelAsync(
                    new ModelAnswers(
                        options.Gateway ?? (options.Yes ? ModelChoice.DefaultGateway : null),
                        options.Endpoint,
                        options.Model,
                        options.Yes
                    ),
                    catalog?.Gateways ?? Gateways.All,
                    prompts,
                    output,
                    log.Warn,
                    options.ModelsHandler,
                    cancellationToken
                )
                .ConfigureAwait(false);
            if (chosen.Cancelled)
            {
                return Cancel();
            }

            model = chosen.Model;
            engineFact = string.Join(",", engines);
            gatewayFact = model?.Gateway.Id ?? "none";
            var reporter = ChooseObservability(catalog?.Observability ?? [], prompts);
            if (reporter.Cancelled)
            {
                return Cancel();
            }

            observability = reporter.Preset;
        }

        var skillDirs = givenSkills
            ?? AskLocations(
                prompts,
                [
                    .. AgentSkill.SkillLocations.Select(location => new PromptOption(
                        location.Dir,
                        location.Dir,
                        location.Hint
                    )),
                ],
                "Install the e2e skill for coding agents?"
            );
        if (skillDirs is null)
        {
            return Cancel();
        }

        skillFact = skillDirs.Count > 0;
        var (copies, links) = AgentSkill.SplitSkillDirs(skillDirs);
        var plannedCopies = AgentSkill.PlanSkillInstall(cwd, copies, bundledSkill);
        var skillInstalls = new List<SkillInstall>();
        foreach (var planned in plannedCopies)
        {
            var proceed = ConfirmSkillInstall(planned, options.Yes, prompts, log);
            if (proceed is null)
            {
                return Cancel();
            }

            if (proceed == true)
            {
                skillInstalls.Add(planned);
            }
        }

        foreach (var (dir, linksTo) in links)
        {
            var planned = AgentSkill.PlanSkillLink(
                cwd,
                dir,
                linksTo,
                bundledSkill,
                AgentSkill.HoldsCopyAfter(linksTo, plannedCopies, skillInstalls)
            );
            if (planned is null)
            {
                continue;
            }

            var proceed = ConfirmSkillInstall(planned, options.Yes, prompts, log);
            if (proceed is null)
            {
                return Cancel();
            }

            if (proceed == true)
            {
                skillInstalls.Add(planned);
            }
        }

        var mcpFiles = givenMcp
            ?? AskLocations(
                prompts,
                [
                    .. McpConfig.McpLocations.Select(location => new PromptOption(
                        location.File,
                        location.File,
                        location.Hint
                    )),
                ],
                "Register the e2e MCP server for coding agents?"
            );
        if (mcpFiles is null)
        {
            return Cancel();
        }

        mcpFact = mcpFiles.Count > 0;
        IReadOnlyList<McpRegistration> mcpRegistrations;
        try
        {
            var plan = McpConfig.PlanMcpRegistration(cwd, mcpFiles);
            mcpRegistrations = plan.Registrations;
            foreach (var link in plan.Links)
            {
                log.Warn("Symlink, not touching: " + link.Relative + " -> " + link.Target + " (e2e mcp server)");
            }
        }
        catch (InvalidOperationException cause)
        {
            log.Error(cause.Message);
            return Done(InitResult.InvalidProject, 2);
        }

        var projectName = pkg.FileName is null ? ProjectNameOf(cwd) : Path.GetFileNameWithoutExtension(pkg.FileName);
        var repositoryRoot = Ci.FindRepositoryRoot(cwd, root);

        // A new config's web target opens an app init recognizes, such as Next.js or Vite, at its dev server's URL.
        ScaffoldApp? app = null;
        if (
            !existingConfig
            && engines.Contains("web")
            && Ci.FindAppDir(cwd, repositoryRoot) is { } appFolder
            && Ci.ReadFrameworkManifest(appFolder) is { } manifest
        )
        {
            var manager = Ci.DetectManager(appFolder, repositoryRoot).Manager;
            switch (DetectFramework(new Project(manifest, name => ReadProjectFile(appFolder, name))))
            {
                case FrameworkApp found:
                    log.Info(DescribeApp(found, manager));
                    app = new ScaffoldApp(found, manager);
                    break;
                case UnsupportedFramework unsupported:
                    log.Warn(
                        $"Found {unsupported.Framework}, but {unsupported.Reason}; set app.url in {E2EConfig.FileName}, see {DocsUrl.Root}{unsupported.Docs}"
                    );
                    break;
            }
        }

        // Only a new config has a scaffold: an existing config keeps its engines, its example tests, and where its app is.
        var scaffold = existingConfig
            ? null
            : Scaffold.CreateScaffold(engines, model, framework, RootNamespaceOf(projectName), app, observability);
        var tests = scaffold is null
            ? []
            : scaffold.Tests.Select(test => new PlannedFile(test.Name + ".cs", test.Content, false)).ToList();
        var newTests = tests.Where(test => !File.Exists(Path.Combine(cwd, test.Relative))).ToList();
        if (example is null)
        {
            foreach (var test in tests.Except(newTests))
            {
                log.Warn("Exists, not touching: " + test.Relative);
            }
        }

        // What the project declared before init adds the engine's packages: an existing config's engines.
        var declared = Package.DeclaredDependencies(pkg);
        IReadOnlyList<KeyValuePair<string, string>> additions = Package.AddDependencies(
            pkg,
            scaffold?.Dependencies ?? Scaffold.RunnerDependencies(framework)
        );
        if (example is null && additions.Count > 0)
        {
            log.Info(
                "Add package references: "
                    + string.Join(", ", additions.Select(addition => addition.Key + "@" + addition.Value))
            );
        }

        // A new config's engines are the ones just chosen; an existing config's are the ones its project references. Only engines a
        // pipeline has a job for: init writes none for an Electron target, which needs a display, or a macOS one, which needs a Mac with the Accessibility permission.
        var engineInstalled = existingConfig
            ? declared.Any(name =>
                name.StartsWith("E2E", StringComparison.OrdinalIgnoreCase)
                && !name.Equals("E2E.Cli", StringComparison.OrdinalIgnoreCase)
                && !name.StartsWith("E2E.Desktop", StringComparison.OrdinalIgnoreCase)
                && !name.StartsWith("E2E.Electron", StringComparison.OrdinalIgnoreCase)
            )
            : engines.Any(id => Ci.HasJob(Engines.GetEnginePreset(id).Platform));

        // Asked once: a later run finds e2e already running in some service's pipeline and leaves the question out.
        var setUp = Ci.Services.Any(service => service.Locate(repositoryRoot).Existing);
        var ci = "none";
        if (engineInstalled && (options.Ci is not null || !setUp))
        {
            var chosen = options.Ci
                ?? (
                    options.Yes
                        ? "none"
                        : prompts.Select(
                            "Add a CI pipeline that runs the tests?",
                            [
                                .. Ci.Services.Select(service => new PromptOption(
                                    service.Id,
                                    service.Label,
                                    service.Hint
                                )),
                                new PromptOption("none", "None", "another CI service"),
                            ],
                            Ci.DetectCiService(repositoryRoot) ?? "none"
                        )
                );
            if (chosen is null)
            {
                return Cancel();
            }

            ci = chosen;
            ciFact = ci;
        }
        else if (!engineInstalled && options.Ci is not null and not "none")
        {
            log.Warn(
                "Ignoring --ci: init writes a pipeline for web, iOS, and Android targets, and the project has none; see "
                    + Ci.GetCiService(options.Ci).Docs
            );
        }

        var ciService = ci == "none" ? null : Ci.GetCiService(ci);
        var ciFile = ciService?.Locate(repositoryRoot);
        var ciRelative = ciFile is null ? "" : Ci.PosixRelative(cwd, Path.Combine(repositoryRoot, ciFile.File));
        if (ciFile?.Existing == true)
        {
            log.Warn("Exists, not touching: " + ciRelative);
        }

        // Nothing is written through a symlink: a linked .github or .gitlab could put the file outside the repository.
        var ciLink =
            ciFile is null || ciFile.Existing
                ? null
                : McpConfig.LinkOnPath(repositoryRoot, Path.Combine(repositoryRoot, ciFile.File));
        if (ciLink is not null)
        {
            log.Warn("Symlink, not touching: " + ciLink.Relative + " -> " + ciLink.Target + " (" + ciRelative + ")");
        }

        var writesCi = ciService is not null && ciFile is not null && !ciFile.Existing && ciLink is null;

        // The pipelines write a JUnit report with the junit logger, which `dotnet test` takes from this package. A TUnit project runs on
        // Microsoft.Testing.Platform, which has no VSTest loggers; an example keeps the project it has.
        var junit =
            writesCi
            && example is null
            && !Package
                .DeclaredDependencies(pkg)
                .Any(name => name.StartsWith("TUnit", StringComparison.OrdinalIgnoreCase))
            // A PackageReference with a Version fails the restore under central package management (NU1008).
            && !Ci.UsesCentralPackageVersions(pkg.Original ?? Package.SerializePackage(pkg), cwd, repositoryRoot);
        if (junit)
        {
            var added = Package.AddDependencies(pkg, [new(Ci.JunitLogger, Ci.JunitLoggerVersion)]);
            if (added.Count > 0)
            {
                additions = [.. additions, .. added];
                log.Info(
                    "Add package references: "
                        + string.Join(", ", added.Select(addition => addition.Key + "@" + addition.Value))
                );
            }
        }

        // An example's project, config, and tests stay as the example has them.
        var files = new List<PlannedFile>();
        if (example is null)
        {
            if (pkg.Original is null || additions.Count > 0)
            {
                files.Add(
                    new PlannedFile(
                        pkg.FileName ?? projectName + ".csproj",
                        Package.SerializePackage(pkg),
                        pkg.Original is not null
                    )
                );
            }

            if (scaffold is not null)
            {
                files.Add(new PlannedFile(E2EConfig.FileName, scaffold.Config, false));
            }

            files.AddRange(newTests);
        }

        if (
            example is null
            && files.Count == 0
            && skillInstalls.Count == 0
            && mcpRegistrations.Count == 0
            && missingIgnore.Count == 0
            && !writesCi
        )
        {
            log.Outro("Nothing to create; project already initialized");
            return Done(InitResult.AlreadyInitialized, 0);
        }

        if (!options.Yes)
        {
            var actions = new List<string>();
            if (example is not null)
            {
                actions.Add(
                    "Keep the "
                        + example.Id
                        + " example in "
                        + (options.Directory ?? "this directory")
                        + " (cancelling removes it)"
                );
            }

            actions.AddRange(files.Select(file => (file.Existing ? "Update " : "Create ") + file.Relative));

            foreach (var install in skillInstalls)
            {
                actions.Add(
                    install is SkillSymlink symlink
                        ? "Link " + symlink.Relative + " -> " + symlink.Target + LinkReplaces(symlink, "replacing")
                        : (
                            install.Links.Count > 0 ? "Replace "
                            : install.Existing ? "Update "
                            : "Create "
                        )
                            + install.Relative
                            + "/"
                );
            }

            actions.AddRange(
                mcpRegistrations.Select(registration =>
                    (registration.Existing ? "Update " : "Create ") + registration.Relative
                )
            );
            if (missingIgnore.Count > 0)
            {
                actions.Add("Update .gitignore");
            }

            if (writesCi)
            {
                actions.Add("Create " + ciRelative);
            }

            // One change per line: a dozen paths in one sentence is unreadable.
            log.Info(string.Join("\n", ["Changes:", .. actions.Select(action => "  - " + action)]));
            if (prompts.Confirm("Apply these changes?") is not true)
            {
                return Cancel();
            }
        }

        // The restore is asked once the plan is accepted and runs after everything is written.
        var restore = options.Install
            ?? (options.Yes ? false : prompts.Confirm("Install dependencies with dotnet restore?", initialValue: true));
        if (restore is null)
        {
            return Cancel();
        }

        installFact = restore.Value;

        // The first write; a directory named on the command line comes into being here.
        System.IO.Directory.CreateDirectory(cwd);
        foreach (var file in files)
        {
            WriteFile(Path.Combine(cwd, file.Relative), file.Content);
            log.Success((file.Existing ? "Updated " : "Created ") + file.Relative);
        }

        foreach (var skill in skillInstalls)
        {
            WriteSkill(cwd, skill, bundledSkill, log);
        }

        if (skillDirs.Count == 0)
        {
            log.Info("Skipped the agent skill; agents can still print it with e2e guide");
        }

        foreach (var registration in mcpRegistrations)
        {
            System.IO.Directory.CreateDirectory(Path.GetDirectoryName(registration.Absolute)!);
            WriteFile(registration.Absolute, registration.Content);
            log.Success(
                (registration.Existing ? "Updated " : "Created ") + registration.Relative + " (e2e mcp server)"
            );
            if (registration.Relative == ".codex/config.toml")
            {
                log.Info(
                    "Codex loads project MCP settings only in trusted projects; start a new Codex session after installing dependencies."
                );
            }
        }

        if (mcpFiles.Count == 0)
        {
            log.Info("Skipped the MCP server; register it later with: " + McpConfig.RegisterCommand);
        }

        if (missingIgnore.Count > 0)
        {
            var prefix = existingIgnore.Length == 0 || existingIgnore.EndsWith('\n') ? "" : "\n";
            WriteFile(gitignorePath, existingIgnore + prefix + string.Join("\n", missingIgnore) + "\n");
            log.Success(
                "Updated .gitignore ("
                    + missingIgnore.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + " entries)"
            );
        }

        if (writesCi)
        {
            WritePipeline(
                ciService!,
                ciFile!,
                ciRelative,
                repositoryRoot,
                cwd,
                pkg.FileName ?? projectName + ".csproj",
                pkg.Original ?? Package.SerializePackage(pkg),
                model,
                observability,
                existingConfig ? File.ReadAllText(Path.Combine(cwd, E2EConfig.FileName)) : null,
                [.. engines.Select(id => Engines.GetEnginePreset(id).Target())],
                declared,
                junit,
                log
            );
        }

        if (restore.Value)
        {
            int exitCode;
            string reason;
            try
            {
                exitCode = await (options.RunInstall ?? RestoreAsync)(cwd, cancellationToken).ConfigureAwait(false);
                reason =
                    exitCode == RestoreTimedOut
                        ? "timed out after " + RestoreTimeout.TotalMinutes + " minutes"
                        : "exit " + exitCode.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            catch (System.ComponentModel.Win32Exception cause)
            {
                (exitCode, reason) = (-1, cause.Message);
            }
            catch (OperationCanceledException)
            {
                output.WriteLine("Cancelled; the scaffold is saved, run dotnet restore to finish");
                return Done(InitResult.Cancelled, 130);
            }

            if (exitCode != 0)
            {
                log.Error("Installation failed (" + reason + "); retry with dotnet restore");
                log.Outro("Scaffold saved");
                return Done(InitResult.InstallFailed, 2);
            }
        }

        // A subscription gateway has no key to set; the sign-in is the step before the first run.
        var chosenGateway = model?.Gateway;
        var subscription = chosenGateway?.Login;
        // A coding agent signs in with its own command, unless a key in the environment already does; an empty one does not.
        var signIn =
            chosenGateway?.Keys?.Any(key => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(key))) == true
                ? null
                : chosenGateway?.SignIn;
        var signInStep = signIn is null ? null : signIn + " to sign in";
        // .NET-only: the executor starts its npm adapter, which a .NET project does not restore, so install it unless one is in reach.
        var adapterStep =
            chosenGateway?.Adapter is { } adapter && !AdapterInstalled(cwd, adapter)
                ? "npm install -D " + adapter
                : null;
        var before = new List<string>();
        if (options.Directory is not null)
        {
            before.Add("cd " + Shell.ShellArgument(options.Directory, options.Windows ?? OperatingSystem.IsWindows()));
        }

        if (adapterStep is not null)
        {
            before.Add(adapterStep);
        }

        if (subscription is not null)
        {
            before.Add("e2e login " + subscription);
        }

        if (signInStep is not null)
        {
            before.Add(signInStep);
        }

        if (options.ContinueWith is not null)
        {
            var windows = options.Windows ?? OperatingSystem.IsWindows();
            var command = string.Join(" ", options.ContinueWith.Select(word => Shell.ShellArgument(word, windows)));
            // .NET-only: the restore is a step the user can skip, so a declined one stands before the command.
            var steps = new List<string>(before);
            if (!restore.Value)
            {
                steps.Insert(options.Directory is null ? 0 : 1, "dotnet restore");
            }

            steps.AddRange(existingConfig ? [] : ContinueSteps(engines, model, observability));
            if (app is not null)
            {
                steps.Add(StartStep(app));
            }
            // Init cannot see an agent's own sign-in, so that step alone does not hold the command back.
            if (steps.All(step => step == signInStep))
            {
                var target =
                    app is not null ? " on " + app.App.Url
                    : scaffold?.NeedsAppUrl == true
                        ? $" on {Environment.GetEnvironmentVariable("APP_URL") ?? DefaultAppUrl} (set APP_URL for another URL)"
                    : "";
                log.Outro($"Starting {command}{target}");
                return Done(InitResult.Scaffolded, 0, ready: true);
            }

            var appUrl =
                scaffold?.NeedsAppUrl == true && Environment.GetEnvironmentVariable("APP_URL") is null
                    ? $"APP_URL={DefaultAppUrl} "
                    : "";
            log.Outro("Next: " + string.Join(", then ", [.. steps, appUrl + command]));
            return Done(InitResult.Scaffolded, 0);
        }

        if (!existingConfig)
        {
            before.AddRange(MissingKeySteps(observability?.Keys ?? []));
        }

        if (app is not null)
        {
            before.Add(StartStep(app));
        }

        log.Outro("Next: " + string.Join(", then ", [.. before, framework.TestCommand]));
        return Done(InitResult.Scaffolded, 0);
    }

    /// <summary>
    /// What a new config still needs before an agent command such as <c>e2e explore</c> can run on it (upstream's
    /// <c>continueSteps</c>): a model, the gateway's key in the environment, and an engine target pointed at the user's app
    /// rather than a placeholder.
    /// </summary>
    private static List<string> ContinueSteps(
        IReadOnlyList<string> engines,
        ScaffoldModel? model,
        ObservabilityPreset? observability
    )
    {
        // A coding agent signed in on this machine needs no key here.
        var chosen = model?.Gateway;
        IReadOnlyList<string> keys = chosen is null || chosen.SignIn is not null ? [] : chosen.Keys ?? [];
        List<string> steps = [];
        if (model is null)
        {
            steps.Add($"add a model to agents in {E2EConfig.FileName}");
        }

        steps.AddRange(MissingKeySteps(keys, observability?.Keys ?? []));

        steps.AddRange(engines.Select(id => Engines.GetEnginePreset(id).PointAtApp).OfType<string>());
        return steps;
    }

    /// <summary>A <c>set KEY</c> step for each list of keys none of which is set (upstream's <c>missingKeySteps</c>).</summary>
    private static IEnumerable<string> MissingKeySteps(params IReadOnlyList<string>[] credentials) =>
        credentials
            .Where(keys => keys.Count > 0 && !keys.Any(key => Environment.GetEnvironmentVariable(key) is not null))
            .Select(keys => "set " + keys[0])
            .Distinct();

    /// <summary>
    /// Asks which observability reporter to set up, when the catalog names one (upstream's <c>chooseObservability</c>).
    /// </summary>
    private static (ObservabilityPreset? Preset, bool Cancelled) ChooseObservability(
        IReadOnlyList<ObservabilityPreset> offered,
        IInitPrompts prompts
    )
    {
        if (offered.Count == 0)
        {
            return (null, false);
        }

        var id = prompts.Select(
            "Set up test observability? No API key needed during setup.",
            [
                .. offered.Select(preset => new PromptOption(preset.Id, preset.Label, preset.Hint)),
                new PromptOption("none", "Skip for now", "local reports only; add observability later"),
            ],
            offered[0].Id
        );
        return id is null ? (null, true) : (offered.FirstOrDefault(preset => preset.Id == id), false);
    }

    /// <summary>Whether <c>node_modules/&lt;adapter&gt;</c> exists from <paramref name="directory"/> up, where the executor looks for it.</summary>
    private static bool AdapterInstalled(string directory, string adapter)
    {
        for (var current = new DirectoryInfo(directory); current is not null; current = current.Parent)
        {
            if (System.IO.Directory.Exists(Path.Combine(current.FullName, "node_modules", adapter)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>.NET-only: detection never stops init, so a regex that times out on a huge config counts as no framework.</summary>
    private static Detection? DetectFramework(Project project)
    {
        try
        {
            return Frameworks.DetectFramework(project);
        }
        catch (System.Text.RegularExpressions.RegexMatchTimeoutException)
        {
            return null;
        }
    }

    /// <summary>A file at the project root as text, or null when there is none or it cannot be read, so detection never stops init (upstream's <c>readProjectFile</c>).</summary>
    private static string? ReadProjectFile(string folder, string name)
    {
        try
        {
            var file = Path.Combine(folder, name);
            return File.Exists(file) ? File.ReadAllText(file) : null;
        }
        catch (Exception cause)
            when (cause is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return null;
        }
    }

    /// <summary>The line init prints for a detected app (upstream's <c>describeApp</c>): the framework, its URL, and the command that starts it.</summary>
    private static string DescribeApp(FrameworkApp app, string manager) =>
        $"Found {app.Framework}: the web target opens {app.Url}; start it with {Ci.RunScriptCommand(manager, app.Dev)} before the tests";

    // .NET-only: upstream's runner starts a detected app from the `server()` it scaffolds; a JSON config cannot declare one.
    private static string StartStep(ScaffoldApp app) =>
        "start your app with " + Ci.RunScriptCommand(app.Manager, app.App.Dev);

    /// <summary>
    /// Plans the pipeline's jobs from the config's targets and writes it, then says what the user still has to do for it to
    /// pass (upstream's <c>writePipeline</c> and <c>planWorkflow</c>). A config that does not read falls back to its project: with
    /// only the web engine one web job runs; with a mobile engine the targets cannot be told apart, and there is no pipeline.
    /// </summary>
    private static void WritePipeline(
        CiService service,
        CiFile file,
        string relative,
        string repositoryRoot,
        string cwd,
        string projectFile,
        string projectText,
        ScaffoldModel? model,
        ObservabilityPreset? observability,
        string? existingConfigText,
        IReadOnlyList<JsonObject> newTargets,
        IReadOnlyList<string> declared,
        bool junit,
        InitLog log
    )
    {
        var config = existingConfigText is null ? null : Ci.ReadConfig(existingConfigText);
        // upstream's `detectMobileBuilds(cwd, dependsOn)`: the app is the nearest folder above the test project with a package.json.
        var appFolder = Ci.FindAppDir(cwd, repositoryRoot);
        var (ios, android) = appFolder is null
            ? (new IosBuild.Custom(), (AndroidBuild)new AndroidBuild.Custom())
            : Ci.DetectMobileBuilds(appFolder, name => Ci.DependsOn(appFolder, name));
        var (manager, yarnBerry) = appFolder is null ? ("npm", false) : Ci.DetectManager(appFolder, repositoryRoot);
        IReadOnlyList<CiTarget> ciTargets = [];
        CiJobs jobs;
        if (existingConfigText is null)
        {
            ciTargets =
            [
                .. newTargets.Select(target => new CiTarget(
                    target["name"]!.GetValue<string>(),
                    target["platform"]!.GetValue<string>()
                )),
            ];
            jobs = Ci.GetCiJobs(ciTargets, ios, android);
        }
        else if (config is not null)
        {
            ciTargets = Ci.ConfigTargets(config);
            jobs = Ci.GetCiJobs(ciTargets, ios, android);
        }
        else if (
            declared.Contains("E2E", StringComparer.OrdinalIgnoreCase)
            && !declared.Any(name =>
                name.StartsWith("E2E.Mobile", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("E2E.Desktop", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("E2E.Electron", StringComparison.OrdinalIgnoreCase)
            )
        )
        {
            log.Warn(
                "The pipeline runs the tests in one web job; run e2e init again once "
                    + E2EConfig.FileName
                    + " reads to split them"
            );
            jobs = new CiJobs(new CiWebJob());
        }
        else
        {
            log.Warn(
                "No pipeline: the mobile jobs need the config's targets; run e2e init again once "
                    + E2EConfig.FileName
                    + " reads"
            );
            return;
        }

        foreach (var notice in Ci.WithoutJobNotices(ciTargets))
        {
            log.Warn(notice);
        }

        if (!jobs.Any)
        {
            log.Warn("No web, iOS, or Android target to run in CI, so no pipeline");
            return;
        }

        var gateways = existingConfigText is null
            ? model is null
                ? []
                : [model.Gateway]
            : config is null
                ? []
                : Ci.GatewaysInConfig(config);
        var reporters = existingConfigText is null
            ? observability is null
                ? []
                : [observability]
            : config is null
                ? []
                : Ci.ObservabilityInConfig(config);
        var secrets = gateways
            .Cast<CatalogEntry>()
            .Concat(reporters)
            .SelectMany(preset => preset.Keys?.Take(1) ?? [])
            .Distinct()
            .ToList();
        var absoluteProject = Path.Combine(cwd, projectFile);
        var appDir =
            appFolder is null || (ios is IosBuild.Custom && android is AndroidBuild.Custom)
                ? ""
                : Ci.PosixRelative(repositoryRoot, appFolder);
        var context = new WorkflowContext(
            Ci.PosixRelative(repositoryRoot, absoluteProject),
            Ci.DotnetVersionOf(projectText),
            secrets,
            jobs,
            file.JobSuffix,
            appDir,
            manager,
            yarnBerry,
            junit,
            appFolder is null || manager != "npm" || Ci.HasNpmLockfile(appFolder, repositoryRoot)
        );
        var absolute = Path.Combine(repositoryRoot, file.File);
        System.IO.Directory.CreateDirectory(Path.GetDirectoryName(absolute)!);
        WriteFile(absolute, service.Render(context));
        log.Success("Created " + relative + " (" + service.Label + ")");
        if (file.Include is not null)
        {
            log.Warn(
                Ci.GitlabPipeline + " exists, not touching it; add this to it to run the e2e jobs:\n" + file.Include
            );
        }

        if (file.Note is not null)
        {
            log.Warn(file.Note);
        }

        foreach (var secret in secrets)
        {
            log.Info(service.SecretHint(secret));
        }

        foreach (var login in gateways.Where(gateway => gateway.Login is not null))
        {
            log.Warn(
                login.Label
                    + " signs in on this machine only, so agent steps fail in CI; use a gateway with an API key there, see "
                    + service.Docs
            );
        }

        foreach (
            var (custom, label, artifact) in new[]
            {
                (
                    jobs.Ios?.Build is IosBuild.Custom,
                    "iOS",
                    $"a .app for the simulator under {(appDir.Length == 0 ? "" : appDir + "/")}build/"
                ),
                (
                    jobs.Android?.Build is AndroidBuild.Custom,
                    "Android",
                    $"an APK at {(appDir.Length == 0 ? "" : appDir + "/")}android/app/build/outputs/apk/release/app-release.apk"
                ),
            }
        )
        {
            if (custom)
            {
                log.Warn(
                    "The "
                        + label
                        + " job's build step is a placeholder that fails: replace it in "
                        + relative
                        + " with your app's build, "
                        + artifact
                );
            }
        }

        if (service.Id == "gitlab" && (jobs.Ios is not null || jobs.Android is not null))
        {
            log.Warn(
                "GitLab's hosted runners can't run a simulator or an emulator: the mobile jobs need self-managed runners; set their tags in "
                    + relative
                    + ", see "
                    + service.Docs
            );
            if (!(existingConfigText ?? "").Contains("E2E_DEVICE", StringComparison.Ordinal))
            {
                log.Warn(
                    "The GitLab mobile jobs boot a device of their own and name it in E2E_DEVICE: set the device of each mobile target from that variable"
                );
            }
        }

        var localModel = existingConfigText is null
            ? model is not null
                && Gateways.TakesEndpoint(model.Gateway)
                && Uri.TryCreate(model.Endpoint ?? Gateways.DefaultEndpoint, UriKind.Absolute, out var endpoint)
                && Urls.IsLoopbackHost(endpoint.Host)
            : config is not null && Ci.ConfigUsesLocalModel(config);
        if (localModel)
        {
            log.Warn(
                "The model endpoint is on this machine, so agent steps fail in CI; point it at a server the runner can reach, see "
                    + service.Docs
            );
        }

        // A JSON config starts no app itself; only one that names a service, which code declares, does.
        if (jobs.Web is not null && !(config is not null && Ci.ConfigStartsApp(config)))
        {
            log.Warn(
                "Nothing starts the app in CI: add a step that starts it before the tests, or serve it from a Define.Server service named in app.service"
            );
        }

        var webTargets = jobs.Web?.Targets?.Count
            ?? ciTargets.Count(target => target.Platform is not ("ios" or "android"));
        if (webTargets > 1 || jobs.Ios?.Targets.Count > 1 || jobs.Android?.Targets.Count > 1)
        {
            log.Warn(
                "A job that runs several targets does not name one: the port takes one target per run, from E2E_TARGET, so set it per job or let the tests choose the target (E2EFixture.TargetName)"
            );
        }

        if (
            jobs.Web is not null && (jobs.Ios is not null || jobs.Android is not null)
            || jobs.Ios is not null && jobs.Android is not null
        )
        {
            log.Warn(
                "Each job runs the whole test project on its target (E2E_TARGET): give each job a --filter for the tests of its platform if they differ"
            );
        }

        if (!junit)
        {
            log.Warn(
                "The pipeline writes no JUnit report: the junit logger comes from the JunitXml.TestLogger package, which init adds to a VSTest project that sets its package versions inline. Add the package yourself, and --logger \"junit;LogFilePath=...\" to the test command, if you want one"
            );
        }
    }

    /// <summary>
    /// .NET-only: the name a new project takes from its directory, as <c>dotnet new</c> names it, with the characters a file
    /// name cannot hold made <c>-</c> (upstream's <c>package.json</c> has no name to choose).
    /// </summary>
    internal static string ProjectNameOf(string directory)
    {
        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory)));
        var invalid = Path.GetInvalidFileNameChars();
        var clean = string.Concat(name.Select(character => invalid.Contains(character) ? '-' : character))
            .Trim('.', ' ');
        return clean.Length == 0 ? "E2ETests" : clean;
    }

    /// <summary>.NET-only: the namespace <c>dotnet new</c> gives a project of this name: every part an identifier.</summary>
    internal static string RootNamespaceOf(string projectName) =>
        string.Join(
            '.',
            projectName
                .Split('.')
                .Select(part =>
                {
                    var identifier = string.Concat(
                        part.Select(character => char.IsLetterOrDigit(character) || character == '_' ? character : '_')
                    );
                    return identifier.Length == 0 || char.IsDigit(identifier[0]) ? "_" + identifier : identifier;
                })
        );

    /// <summary>
    /// Runs <c>dotnet restore</c> in <paramref name="cwd"/> with the terminal of this process (upstream's <c>spawnSync(manager,
    /// ['install'], { stdio: 'inherit' })</c>), bounded by <see cref="RestoreTimeout"/>. A cancel or a timeout kills the process tree.
    /// </summary>
    private static async Task<int> RestoreAsync(string cwd, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo("dotnet") { WorkingDirectory = cwd, UseShellExecute = false };
        start.ArgumentList.Add("restore");
        using var process = Process.Start(start) ?? throw new Win32Exception("could not start dotnet");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(RestoreTimeout);
        try
        {
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            return process.ExitCode;
        }
        catch (OperationCanceledException)
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // It exited between the cancel and the kill.
            }

            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }

            return RestoreTimedOut;
        }
    }

    /// <summary>
    /// Whether a planned skill write goes ahead. An entry a write cannot pass, or a symlink init would write through, is
    /// skipped with a warning naming it; a linked skill directory is replaced when the user agrees, never under
    /// <c>--yes</c>. Null when the user leaves the question (upstream's cancel symbol).
    /// </summary>
    private static bool? ConfirmSkillInstall(SkillInstall planned, bool yes, IInitPrompts prompts, InitLog log)
    {
        if (planned.Obstacles.Count > 0)
        {
            log.Warn("Broken, not touching: " + AgentSkill.DescribeObstacles(planned));
            return false;
        }

        if (planned.Links.Count == 0)
        {
            return true;
        }

        if (yes || !AgentSkill.ReplaceableLinks(planned))
        {
            log.Warn("Symlink, not touching: " + AgentSkill.DescribeLinks(planned));
            return false;
        }

        var replacement = planned is SkillSymlink symlink ? "a link to " + symlink.Target : "a copy of the skill";
        return prompts.Confirm(
            "Replace the symlink " + AgentSkill.DescribeLinks(planned) + " with " + replacement + "?",
            initialValue: false
        );
    }

    /// <summary>What a link takes the place of, for the summary (<c>replacing</c>) and the success line (<c>replaced</c>); empty when nothing is there.</summary>
    private static string LinkReplaces(SkillInstall install, string verb)
    {
        var what =
            install.Links.Count > 0 ? "the symlink"
            : install.Existing ? "the copy"
            : null;
        return what is null ? "" : " (" + verb + " " + what + ")";
    }

    /// <summary>Asks where an agent-facing artifact (the skill, the MCP registration) goes, every location preselected.</summary>
    private static IReadOnlyList<string>? AskLocations(
        IInitPrompts prompts,
        IReadOnlyList<PromptOption> locations,
        string message
    ) => prompts.MultiSelect(message, locations, [.. locations.Select(location => location.Value)]);

    /// <summary>Removes a symlink without touching what it leads to.</summary>
    private static void RemoveLink(string absolute)
    {
        // FileInfo.Attributes reads the link itself and never throws, even for a link whose target is gone.
        if (
            OperatingSystem.IsWindows()
            && ((int)new FileInfo(absolute).Attributes & (int)FileAttributes.Directory) != 0
        )
        {
            System.IO.Directory.Delete(absolute);
            return;
        }

        File.Delete(absolute);
    }

    private static void WriteSkill(string cwd, SkillInstall skill, IReadOnlyList<SkillFile> bundled, InitLog log)
    {
        foreach (var link in skill.Links)
        {
            RemoveLink(Path.GetFullPath(Path.Combine(cwd, link.Relative)));
        }

        if (skill is SkillSymlink symlink)
        {
            var absolute = Path.GetFullPath(Path.Combine(cwd, symlink.Relative));
            if (symlink.Existing)
            {
                System.IO.Directory.Delete(absolute, recursive: true);
            }

            System.IO.Directory.CreateDirectory(Path.GetDirectoryName(absolute)!);
            try
            {
                System.IO.Directory.CreateSymbolicLink(
                    absolute,
                    symlink.Target.Replace('/', Path.DirectorySeparatorChar)
                );
                log.Success("Linked " + symlink.Relative + " -> " + symlink.Target + LinkReplaces(symlink, "replaced"));
                return;
            }
            catch (Exception error)
                when (error
                        is IOException
                            or UnauthorizedAccessException
                            or NotSupportedException
                            or PlatformNotSupportedException
                )
            {
                // Windows lets only a privileged account create a symlink; a copy serves the agent the same.
                log.Warn("Could not link " + symlink.Relative + " (" + error.Message + "); writing a copy instead");
                foreach (var file in bundled)
                {
                    var target = Path.Combine(absolute, file.Relative);
                    System.IO.Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    WriteFile(target, file.Content);
                }

                log.Success(
                    "Created "
                        + symlink.Relative
                        + "/ ("
                        + bundled.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)
                        + " files)"
                );
                return;
            }
        }

        var copy = (SkillCopy)skill;
        AgentSkill.WriteSkillCopy(cwd, copy, WriteFile);
        log.Success(
            (
                copy.Links.Count > 0 ? "Replaced "
                : copy.Existing ? "Updated "
                : "Created "
            )
                + copy.Relative
                + "/ ("
                + AgentSkill.DescribeCopy(copy)
                + ")"
        );
    }

    /// <summary>Writes through a unique temp name, then moves it over the target, so a crash never leaves a half-written file (.NET-only; upstream writes in place).</summary>
    private static void WriteFile(string path, string content)
    {
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, content, Utf8);
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            File.Delete(temp);
        }
    }

    [GeneratedRegex(@"\A[A-Za-z0-9_./@%+=:,-]+\z")]
    private static partial Regex SafeShellText();

    /// <summary>.NET-only: the plain lines the port prints where upstream uses clack's log (<c>clack.log.info</c>, <c>warn</c>, <c>error</c>, <c>success</c>, <c>intro</c>, <c>outro</c>).</summary>
    private sealed class InitLog(TextWriter output)
    {
        public void Intro(string text) => output.WriteLine(Program.Clean(text));

        public void Outro(string text) => output.WriteLine(Program.Clean(text));

        public void Info(string text) => output.WriteLine(Program.Clean(text));

        public void Success(string text) => output.WriteLine(Program.Clean(text));

        public int Cancelled()
        {
            output.WriteLine("Cancelled; no changes were made");
            return 0;
        }

        public void Warn(string text) => output.WriteLine("warning: " + Program.Clean(text));

        public void Error(string text) => output.WriteLine("error: " + Program.Clean(text));
    }
}

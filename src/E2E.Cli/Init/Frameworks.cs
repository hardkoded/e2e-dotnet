// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Cli;

/// <summary>The parts of <c>package.json</c> a detector reads (upstream's <c>FrameworkManifest</c>).</summary>
/// <param name="Dependencies">The <c>dependencies</c>, by package name.</param>
/// <param name="DevDependencies">The <c>devDependencies</c>, by package name.</param>
/// <param name="Scripts">The <c>scripts</c>, by name.</param>
internal sealed record FrameworkManifest(
    IReadOnlyDictionary<string, string>? Dependencies = null,
    IReadOnlyDictionary<string, string>? DevDependencies = null,
    IReadOnlyDictionary<string, string>? Scripts = null
);

/// <summary>The scripts a pipeline builds and serves a production app with.</summary>
/// <param name="Build">The script the pipeline runs before <c>e2e run</c>.</param>
/// <param name="Start">The script that serves the build.</param>
internal sealed record ProductionScriptNames(string Build, string Start);

/// <summary>What <see cref="Frameworks.DetectFramework"/> finds (upstream's <c>Detection</c>).</summary>
internal abstract record Detection;

/// <summary>An app init can start: the URL it answers on and the package.json scripts that serve it (upstream's <c>FrameworkApp</c>).</summary>
/// <param name="Framework">The framework's name, for the line init prints.</param>
/// <param name="Docs">The docs page for the framework, under the docs site.</param>
/// <param name="Url">The URL the app answers on.</param>
/// <param name="Dev">The script that starts the dev server, which a local run starts or reuses.</param>
/// <param name="Production">
/// The production build CI tests: the script the pipeline runs before <c>e2e run</c>, and the script that serves its output
/// on the same port. Null when the project has no such scripts or they listen elsewhere.
/// </param>
internal sealed record FrameworkApp(
    string Framework,
    string Docs,
    string Url,
    string Dev,
    ProductionScriptNames? Production = null
) : Detection;

/// <summary>A framework init found but cannot start, with the reason, so the user knows to set the target by hand (upstream's <c>UnsupportedFramework</c>).</summary>
/// <param name="Framework">The framework's name.</param>
/// <param name="Docs">The docs page for the framework, under the docs site.</param>
/// <param name="Reason">Why init cannot start it.</param>
internal sealed record UnsupportedFramework(string Framework, string Docs, string Reason) : Detection;

/// <summary>What a framework reads: package.json, and files at the project root (upstream's <c>Project</c>).</summary>
/// <param name="Manifest">The parts of package.json a framework reads.</param>
/// <param name="ReadFile">A file at the project root as text, or null when there is none.</param>
internal sealed record Project(FrameworkManifest Manifest, Func<string, string?> ReadFile);

/// <summary>One framework init can set up (upstream's <c>Framework</c>).</summary>
internal interface IFramework
{
    /// <summary>Whether the project uses this framework, from its package.json. The first framework that claims a project owns it.</summary>
    bool Claims(FrameworkManifest manifest);

    /// <summary>How to start the app of a project this framework claims, or why init cannot.</summary>
    Detection Detect(Project project);

    /// <summary>The scripts that build and serve the production app on any port, for an existing config; only a framework with a production server has them.</summary>
    ProductionScriptNames? ProductionScripts(FrameworkManifest manifest) => null;
}

/// <summary>
/// Upstream's <c>cli/init/frameworks.ts</c>: the app frameworks <c>e2e init</c> recognizes, so a new config's web target starts
/// the app with its own scripts on its own port instead of a placeholder URL. Each framework is a class under
/// <c>Frameworks/</c>, tried in the order <c>Registry</c> lists them (upstream's <c>FRAMEWORKS</c>).
/// </summary>
internal static class Frameworks
{
    /// <summary>The frameworks init tries, in order. A framework built on another one goes before it: Next.js before Vite, since a Next.js app can list <c>vite</c> too.</summary>
    private static readonly IFramework[] Registry = [new NextJs(), new Vite()];

    /// <summary>How to start the app of the framework that owns the project, or null when no framework claims it.</summary>
    public static Detection? DetectFramework(Project project) => Owner(project.Manifest)?.Detect(project);

    /// <summary>
    /// The scripts that build and serve the production app of the framework that owns the project, whatever port they use, or
    /// null when it has none or the project lacks either script. A pipeline added to an existing config builds when that config
    /// runs the start script.
    /// </summary>
    public static ProductionScriptNames? ProductionScripts(FrameworkManifest manifest) =>
        Owner(manifest)?.ProductionScripts(manifest);

    /// <summary>The first framework that claims the project, which answers every question about it.</summary>
    private static IFramework? Owner(FrameworkManifest manifest) =>
        Registry.FirstOrDefault(framework => framework.Claims(manifest));
}

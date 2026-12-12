// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Reports;

namespace E2E.Engine;

/// <summary>Upstream's <c>keyboard</c> hooks of an engine (<c>engine/index.ts</c>): typing, pressing, and dismissing.</summary>
public sealed record EngineKeyboardSpec
{
    /// <summary>Types text into the focused field; <c>replace</c> clears the field first.</summary>
    public Func<string, bool, OperationContext, Task>? Type { get; init; }

    /// <summary>Presses one key, in the contract's key grammar.</summary>
    public Func<string, OperationContext, Task>? Press { get; init; }

    /// <summary>Dismisses the on-screen keyboard.</summary>
    public Func<OperationContext, Task>? Dismiss { get; init; }
}

/// <summary>Upstream's <c>session</c> hooks of an engine: opening, navigating back, resizing, switching and closing tabs, restarting, and resetting the app.</summary>
public sealed record EngineSessionSpec
{
    public Func<string, OperationContext, Task>? Open { get; init; }

    /// <summary>
    /// Opens a link in the app under test, as a deep link or a universal link would: <c>App.OpenAsync(path)</c> on a target that declares
    /// <c>app.linkBase</c> lands here with the link joined and its scheme checked. A device engine's hook; a target whose engine lacks it
    /// cannot declare <c>linkBase</c>. Upstream's <c>session.openLink</c>.
    /// </summary>
    public Func<string, OperationContext, Task>? OpenLink { get; init; }

    public Func<OperationContext, Task>? Back { get; init; }

    public Func<ViewportSize, OperationContext, Task>? Resize { get; init; }

    /// <summary>
    /// Shows the open tab at a zero-based index, in the order the tabs opened, as <see cref="EngineSnapshot.Tabs"/> counts them. An index with
    /// no open tab is an <c>ACTION_FAILED</c> the model reads.
    /// </summary>
    public Func<int, OperationContext, Task>? SwitchTab { get; init; }

    /// <summary>
    /// Closes the open tab at a zero-based index, counted as <see cref="SwitchTab"/> counts them. When it was the tab shown, the engine shows
    /// another, such as the tab that opened it. An index with no open tab, or the last open tab, is an <c>ACTION_FAILED</c> the model reads.
    /// </summary>
    public Func<int, OperationContext, Task>? CloseTab { get; init; }

    public Func<OperationContext, Task>? Restart { get; init; }

    public Func<OperationContext, Task>? Reset { get; init; }
}

/// <summary>
/// capability: screens - requires observation. The screens of a session, each addressable on its own: an engine that declares it honors
/// <see cref="OperationContext.Screen"/> on every call that reads or acts on a screen, without making that screen the active one. Every
/// <c>id</c> parameter takes <see cref="OperationContext.FirstScreen"/> too. An id that names no open screen is <c>ACTION_FAILED</c>.
/// Upstream's <c>EngineScreens</c>.
/// </summary>
public sealed record EngineScreensSpec
{
    /// <summary>The open screens, in the order they opened. A session that has shown nothing yet has none.</summary>
    public Func<OperationContext, Task<IReadOnlyList<EngineScreen>>>? List { get; init; }

    /// <summary>Makes a screen the active one, and brings it to the front where the platform has a front.</summary>
    public Func<string, OperationContext, Task>? Activate { get; init; }

    /// <summary>Closes a screen. The engine picks the next active one when it was active.</summary>
    public Func<string, OperationContext, Task>? Close { get; init; }

    /// <summary>Opens a blank screen, which becomes neither active nor first. Null where only the app opens screens.</summary>
    public Func<OperationContext, Task<EngineScreen>>? Open { get; init; }
}

/// <summary>
/// What an engine adds to the core <c>context</c> and to each <c>screen</c>, instead of a fixture of its own: <c>url</c> and <c>goto</c> on a
/// browser's screens. Upstream's <c>Engine.members</c>.
/// </summary>
public sealed record EngineMembersSpec
{
    /// <summary>Declares what the engine adds to the core <c>context</c>.</summary>
    public Delegate? Context { get; init; }

    /// <summary>
    /// Builds the <c>context</c> a test reads, over what the harness made for it, for an engine whose context has a type of its own (a mobile
    /// engine's <c>MobileContext</c>). .NET-only: the core cannot construct a type of the engine's assembly, and upstream's <c>extend</c> adds the
    /// members to the core context instead. The context it returns reads the engine's members through <see cref="E2E.Context.Members{T}"/>.
    /// </summary>
    public Func<ContextInit, Context>? ContextFactory { get; init; }

    /// <summary>Declares what the engine adds to each <c>screen</c>; runs once per screen. Requires <see cref="EngineSpec.Screens"/>.</summary>
    public Delegate? Screen { get; init; }
}

/// <summary>Upstream's <c>state</c> hooks of an engine: capturing and restoring the app's state.</summary>
public sealed record EngineStateSpec
{
    public Func<OperationContext, Task<EngineStorageData>>? Capture { get; init; }

    public Func<EngineStorageData, OperationContext, Task>? Restore { get; init; }
}

/// <summary>Upstream's <c>artifacts</c> hooks of an engine: the screenshot, and video started and stopped together.</summary>
public sealed record EngineArtifactsSpec
{
    /// <summary>
    /// Captures a redacted screenshot and returns it as a PNG <see cref="Blob"/>; the session numbers, names, and writes the file
    /// (upstream's <c>screenshot(options, call)</c>). Only an engine that declares <see cref="EngineSpec.FullPageScreenshots"/> receives the options.
    /// </summary>
    public Func<EngineScreenshotOptions?, OperationContext, Task<Blob>>? Screenshot { get; init; }

    public Func<OperationContext, Task>? StartVideo { get; init; }

    public Func<OperationContext, Task<IReadOnlyList<VideoSegment>>>? StopVideo { get; init; }
}

/// <summary>
/// Upstream's <c>Engine</c> (<c>engine/index.ts</c>): what an engine author declares, handed to <see cref="EngineManifest.DefineEngine"/>.
/// Every member is optional; <see cref="EngineManifest.DefineEngine"/> validates the combination and computes the capability set.
/// </summary>
public sealed record EngineSpec
{
    /// <summary>The engine's name, shown in reports and in error messages.</summary>
    public string? Name { get; init; }

    /// <summary>The engine's version, recorded in reports and used to key saved sessions.</summary>
    public string? Version { get; init; }

    /// <summary>The platform label the engine drives, such as <c>web</c>, <c>ios</c>, or <c>android</c>. Required: a target's platform comes only from its engine.</summary>
    public string? Platform { get; init; }

    /// <summary>The most workers the engine serves per target.</summary>
    public int? Workers { get; init; }

    /// <summary>Takes one fresh observation of the surface under test.</summary>
    public Func<OperationContext, ObserveOptions?, Task<EngineSnapshot>>? Observe { get; init; }

    /// <summary>
    /// Reads only the requested, allow-listed rendered properties of a node the engine minted, without changing app state; needs
    /// <see cref="Observe"/>. Throw a retryable <c>NODE_STALE</c> if the node no longer binds. The harness redacts the values.
    /// </summary>
    public Func<
        NodeRef,
        IReadOnlyList<string>,
        OperationContext,
        Task<IReadOnlyDictionary<string, string>>
    >? ReadStyle { get; init; }

    /// <summary>
    /// Measures how much of a node <see cref="Locate"/> returned is inside the viewport, for <c>toBeInViewport</c>, without scrolling or changing
    /// app state; needs <see cref="Locate"/>. Throw <c>NODE_STALE</c> if the node no longer binds, and <c>UNSUPPORTED_CAPABILITY</c> for a
    /// node whose geometry the platform does not report.
    /// </summary>
    public Func<NodeRef, OperationContext, Task<ViewportIntersection>>? ViewportIntersection { get; init; }

    /// <summary>Resolves a query against the surface, returning the nodes it matches.</summary>
    public Func<LocatorExpression, OperationContext, Task<IReadOnlyList<SemanticNode>>>? Locate { get; init; }

    /// <summary>Performs one locator action on a node of the observation or of a resolution.</summary>
    public Func<NodeRef, LocatorAction, OperationContext, Task>? Perform { get; init; }

    /// <summary>The action kinds <see cref="Perform"/> honors, each once; required with <see cref="Perform"/>.</summary>
    public IReadOnlyList<string>? Actions { get; init; }

    /// <summary>Whether the tap actions accept modifier keys; only with <see cref="Perform"/>.</summary>
    public bool? TapModifiers { get; init; }

    /// <summary>
    /// <see cref="Prepare"/> binds the target to the device <c>EnginePrepareInfo.Device</c> names, for <c>e2e run --device</c>, over the device
    /// the engine was configured with; needs <see cref="Prepare"/>. Declared and carried in the manifest; the port has no <c>--device</c> flag to read it yet (#2213).
    /// </summary>
    public bool? SelectsDevice { get; init; }

    /// <summary>The engine grants <c>app.permissions: 'all'</c>. Declared and carried in the manifest; the port does not read it yet (#2213).</summary>
    public bool? GrantsAllPermissions { get; init; }

    /// <summary>
    /// The engine reads the object form of <c>app.launchArguments</c> from <c>EngineAppInfo.LaunchArgumentValues</c>. Without it the harness
    /// refuses an object at config load.
    /// </summary>
    public bool? LaunchArgumentValues { get; init; }

    /// <summary>
    /// The engine captures the whole scrollable page: <see cref="EngineArtifactsSpec.Screenshot"/> honors <see cref="EngineScreenshotOptions"/> and
    /// <c>Observe</c> honors <see cref="ObserveOptions.FullPage"/> beside <see cref="ObserveOptions.Pixels"/>. Requires <c>Artifacts</c>. A full-page
    /// capture masks every secure field on the page, not only those in the viewport. Without it the harness fails a full-page capture with
    /// <c>UNSUPPORTED_CAPABILITY</c> before it reaches the engine.
    /// </summary>
    public bool? FullPageScreenshots { get; init; }

    /// <summary>
    /// How long the state behind the engine's fixtures, <c>app</c>, and <c>screen</c> lives: <see cref="EngineIsolation.Attempt"/> (the
    /// default) or <see cref="EngineIsolation.Worker"/>.
    /// </summary>
    public string? Isolation { get; init; }

    /// <summary>Performs one pointer action at a viewport point, with no node behind it.</summary>
    public Func<Point, PointerAction, OperationContext, Task>? PerformAt { get; init; }

    /// <summary>The pointer action kinds <see cref="PerformAt"/> honors, each once; required with <see cref="PerformAt"/>.</summary>
    public IReadOnlyList<string>? PointerActions { get; init; }

    /// <summary>Input to the focused field; needs <see cref="Observe"/>.</summary>
    public EngineKeyboardSpec? Keyboard { get; init; }

    /// <summary>capability: screens - requires observation. The session's tabs or windows, each addressable; see <see cref="EngineScreensSpec"/>.</summary>
    public EngineScreensSpec? Screens { get; init; }

    /// <summary>What this engine adds to the core <c>context</c> and to each <c>screen</c>; see <see cref="EngineMembersSpec"/>.</summary>
    public EngineMembersSpec? Members { get; init; }

    /// <summary>
    /// A fresh handle with the same options: a host on it is isolated from this one's, with cookies, storage, and app data of its own, and both run
    /// at once. <c>context.create()</c> hosts the context it makes on one. Without it the engine cannot host a second context beside the test's.
    /// Read in the process that holds the handle, never over the protocol. Upstream's <c>sibling</c>.
    /// </summary>
    public Func<EngineHandle>? Sibling { get; init; }

    /// <summary>The app's session hooks.</summary>
    public EngineSessionSpec? Session { get; init; }

    /// <summary>The app's state hooks.</summary>
    public EngineStateSpec? State { get; init; }

    /// <summary>The app's artifact hooks.</summary>
    public EngineArtifactsSpec? Artifacts { get; init; }

    /// <summary>The secrets the engine's options hold, as handles; each name is kept once.</summary>
    public IReadOnlyList<Secret>? Secrets { get; init; }

    /// <summary>Checks the app a target declares against what the engine can drive, at config load. May return the app's identity, or null as upstream's <c>void</c>.</summary>
    public Func<EngineAppDeclaration, EngineValidateOptions, EngineValidateResult?>? Validate { get; init; }

    /// <summary>Prepares the engine for a run. Returns what prepare learned that the run must honour, or null when it bound nothing.</summary>
    public Func<EnginePrepareInfo, Task<EnginePrepareResult?>>? Prepare { get; init; }

    /// <summary>Finishes a run.</summary>
    public Func<EngineFinishInfo, Task>? Finish { get; init; }

    /// <summary>Reports the engine's readiness checks.</summary>
    public Func<EngineDoctorInfo, Task<IReadOnlyList<EngineDoctorCheck>>>? Doctor { get; init; }

    /// <summary>Initializes a worker.</summary>
    public Func<EngineInitInfo, Task>? Init { get; init; }

    /// <summary>Starts an attempt on the engine.</summary>
    public Func<EngineAttemptContext, Task>? StartAttempt { get; init; }

    /// <summary>Settles an attempt, rethrowing a failure no step awaited.</summary>
    public Func<EngineCleanupContext, Task>? SettleAttempt { get; init; }

    /// <summary>Ends an attempt's isolation, within the cleanup budget.</summary>
    public Func<EngineCleanupContext, Task>? EndAttempt { get; init; }

    /// <summary>Disposes the engine's worker.</summary>
    public Func<EngineDisposeContext, Task>? Dispose { get; init; }

    /// <summary>
    /// Fixture factories, by name. A name is lower-camel and not one a universal fixture uses (<c>agent</c>, <c>app</c>, <c>screen</c>,
    /// <c>platform</c>, <c>request</c>, <c>services</c>, <c>session</c>).
    /// </summary>
    public IReadOnlyDictionary<string, Delegate>? Fixtures { get; init; }
}

/// <summary>Upstream's <c>EngineIsolation</c> (<c>engine/index.ts</c>): how long the state behind an engine's fixtures, <c>app</c>, and <c>screen</c> lives.</summary>
public static class EngineIsolation
{
    /// <summary>The state ends with the attempt; the default.</summary>
    public const string Attempt = "attempt";

    /// <summary>The state outlives an attempt and lives as long as the worker.</summary>
    public const string Worker = "worker";
}

/// <summary>
/// Upstream's engine handle (<c>defineEngine</c>'s result, <c>engine/manifest.ts</c>): the validated engine with its capability set. A handle
/// is only built by <see cref="EngineManifest.DefineEngine"/>.
/// </summary>
public sealed class EngineHandle
{
    internal EngineHandle(EngineSpec spec, IReadOnlySet<string> capabilities)
    {
        Spec = spec;
        Capabilities = capabilities;
    }

    /// <summary>The spec this handle was built from, which every hook is called on.</summary>
    internal EngineSpec Spec { get; }

    public string Name => Spec.Name!;

    public string Version => Spec.Version!;

    public string Platform => Spec.Platform!;

    public int? Workers => Spec.Workers;

    /// <summary>The capabilities the spec declares: <c>observation</c>, <c>computed-style</c>, <c>actions</c>, <c>location</c>, <c>viewport-intersection</c>, <c>pointer</c>, <c>keyboard</c>, <c>state</c>, <c>artifacts</c>, and each fixture name.</summary>
    public IReadOnlySet<string> Capabilities { get; }

    /// <summary>The action kinds <see cref="Perform"/> honors, or null without the actions capability.</summary>
    public IReadOnlyList<string>? Actions => Spec.Actions;

    /// <summary>Whether the tap actions take modifier keys; null when the spec does not declare it.</summary>
    public bool? TapModifiers => Spec.TapModifiers == true ? true : null;

    /// <summary>The pointer action kinds <see cref="PerformAt"/> honors, or null without the pointer capability.</summary>
    public IReadOnlyList<string>? PointerActions => Spec.PointerActions;

    /// <summary>Whether <c>Prepare</c> binds the device <c>--device</c> names; null when the spec does not declare it.</summary>
    public bool? SelectsDevice => Spec.SelectsDevice == true ? true : null;

    /// <summary>Whether the engine grants <c>app.permissions: 'all'</c>; null when the spec does not declare it.</summary>
    public bool? GrantsAllPermissions => Spec.GrantsAllPermissions == true ? true : null;

    /// <summary>Whether the engine reads the object form of <c>app.launchArguments</c>; null when the spec does not declare it.</summary>
    public bool? LaunchArgumentValues => Spec.LaunchArgumentValues == true ? true : null;

    /// <summary>Whether the engine captures the whole page; null when the spec does not declare it.</summary>
    public bool? FullPageScreenshots => Spec.FullPageScreenshots == true ? true : null;

    /// <summary><see cref="EngineIsolation.Worker"/> when the engine's fixtures, app, and screen outlive an attempt; null for the default, <see cref="EngineIsolation.Attempt"/>.</summary>
    public string? Isolation => Spec.Isolation == EngineIsolation.Worker ? EngineIsolation.Worker : null;

    public Func<OperationContext, ObserveOptions?, Task<EngineSnapshot>>? Observe => Spec.Observe;

    public Func<
        NodeRef,
        IReadOnlyList<string>,
        OperationContext,
        Task<IReadOnlyDictionary<string, string>>
    >? ReadStyle => Spec.ReadStyle;

    public Func<NodeRef, OperationContext, Task<ViewportIntersection>>? ViewportIntersection =>
        Spec.ViewportIntersection;

    public Func<LocatorExpression, OperationContext, Task<IReadOnlyList<SemanticNode>>>? Locate => Spec.Locate;

    public Func<NodeRef, LocatorAction, OperationContext, Task>? Perform => Spec.Perform;

    public Func<Point, PointerAction, OperationContext, Task>? PerformAt => Spec.PerformAt;

    public EngineKeyboardSpec? Keyboard => Spec.Keyboard;

    /// <summary>The session's tabs or windows, each addressable (capability <c>screens</c>); null when the engine declares none.</summary>
    public EngineScreensSpec? Screens => Spec.Screens;

    /// <summary>What the engine adds to the core <c>context</c> and to each <c>screen</c>; null when it adds none.</summary>
    public EngineMembersSpec? Members => Spec.Members;

    /// <summary>A fresh handle with the same options, for a second isolated host; null when the engine cannot host one.</summary>
    public Func<EngineHandle>? Sibling => Spec.Sibling;

    public EngineSessionSpec? Session => Spec.Session;

    public EngineStateSpec? State => Spec.State;

    public EngineArtifactsSpec? Artifacts => Spec.Artifacts;

    /// <summary>The secrets the engine holds, each name once; null when the spec declares none.</summary>
    public IReadOnlyList<Secret>? Secrets => Spec.Secrets;

    public IReadOnlyDictionary<string, Delegate>? Fixtures => Spec.Fixtures;

    public Func<EngineAppDeclaration, EngineValidateOptions, EngineValidateResult?>? Validate => Spec.Validate;

    public Func<EnginePrepareInfo, Task<EnginePrepareResult?>>? Prepare => Spec.Prepare;

    public Func<EngineFinishInfo, Task>? Finish => Spec.Finish;

    public Func<EngineDoctorInfo, Task<IReadOnlyList<EngineDoctorCheck>>>? Doctor => Spec.Doctor;

    public Func<EngineInitInfo, Task>? Init => Spec.Init;

    public Func<EngineAttemptContext, Task>? StartAttempt => Spec.StartAttempt;

    public Func<EngineCleanupContext, Task>? SettleAttempt => Spec.SettleAttempt;

    public Func<EngineCleanupContext, Task>? EndAttempt => Spec.EndAttempt;

    public Func<EngineDisposeContext, Task>? Dispose => Spec.Dispose;

    /// <summary>
    /// This handle with the run and the attempt named in the context of every call that carries none. .NET-only: upstream's engine calls are built by the session
    /// that makes them, one handle each, so a call knows its attempt. A handle several attempts share (a test's own and the contexts it makes) reads it from the call.
    /// </summary>
    internal EngineHandle Stamped(string runId, string attemptId)
    {
        OperationContext Stamp(OperationContext context) =>
            context with
            {
                RunId = context.RunId.Length == 0 ? runId : context.RunId,
                AttemptId = context.AttemptId.Length == 0 ? attemptId : context.AttemptId,
            };

        var spec = Spec;
        return new EngineHandle(
            spec with
            {
                Observe = spec.Observe is { } observe ? (context, options) => observe(Stamp(context), options) : null,
                ReadStyle = spec.ReadStyle is { } readStyle
                    ? (node, properties, context) => readStyle(node, properties, Stamp(context))
                    : null,
                ViewportIntersection = spec.ViewportIntersection is { } intersect
                    ? (node, context) => intersect(node, Stamp(context))
                    : null,
                Locate = spec.Locate is { } locate ? (expression, context) => locate(expression, Stamp(context)) : null,
                Perform = spec.Perform is { } perform
                    ? (node, action, context) => perform(node, action, Stamp(context))
                    : null,
                PerformAt = spec.PerformAt is { } performAt
                    ? (point, action, context) => performAt(point, action, Stamp(context))
                    : null,
                Keyboard = spec.Keyboard is { } keyboard
                    ? keyboard with
                    {
                        Type = keyboard.Type is { } type
                            ? (text, replace, context) => type(text, replace, Stamp(context))
                            : null,
                        Press = keyboard.Press is { } press ? (key, context) => press(key, Stamp(context)) : null,
                        Dismiss = keyboard.Dismiss is { } dismiss ? context => dismiss(Stamp(context)) : null,
                    }
                    : null,
                Screens = spec.Screens is { } screens
                    ? screens with
                    {
                        List = screens.List is { } list ? context => list(Stamp(context)) : null,
                        Activate = screens.Activate is { } activate
                            ? (id, context) => activate(id, Stamp(context))
                            : null,
                        Close = screens.Close is { } close ? (id, context) => close(id, Stamp(context)) : null,
                        Open = screens.Open is { } open ? context => open(Stamp(context)) : null,
                    }
                    : null,
                Session = spec.Session is { } session
                    ? session with
                    {
                        Open = session.Open is { } openUrl ? (url, context) => openUrl(url, Stamp(context)) : null,
                        OpenLink = session.OpenLink is { } openLink
                            ? (url, context) => openLink(url, Stamp(context))
                            : null,
                        Back = session.Back is { } back ? context => back(Stamp(context)) : null,
                        Resize = session.Resize is { } resize ? (size, context) => resize(size, Stamp(context)) : null,
                        SwitchTab = session.SwitchTab is { } switchTab
                            ? (index, context) => switchTab(index, Stamp(context))
                            : null,
                        CloseTab = session.CloseTab is { } closeTab
                            ? (index, context) => closeTab(index, Stamp(context))
                            : null,
                        Restart = session.Restart is { } restart ? context => restart(Stamp(context)) : null,
                        Reset = session.Reset is { } reset ? context => reset(Stamp(context)) : null,
                    }
                    : null,
                State = spec.State is { } state
                    ? state with
                    {
                        Capture = state.Capture is { } capture ? context => capture(Stamp(context)) : null,
                        Restore = state.Restore is { } restore
                            ? (data, context) => restore(data, Stamp(context))
                            : null,
                    }
                    : null,
                Artifacts = spec.Artifacts is { } artifacts
                    ? artifacts with
                    {
                        Screenshot = artifacts.Screenshot is { } screenshot
                            ? (options, context) => screenshot(options, Stamp(context))
                            : null,
                        StartVideo = artifacts.StartVideo is { } start ? context => start(Stamp(context)) : null,
                        StopVideo = artifacts.StopVideo is { } stop ? context => stop(Stamp(context)) : null,
                    }
                    : null,
            },
            Capabilities
        );
    }
}

/// <summary>
/// Upstream's <c>defineEngine</c> and <c>isEngineHandle</c> (<c>engine/manifest.ts</c>). The engine manifest: <see cref="DefineEngine"/> validates an
/// engine at config load, synchronously and loudly, and computes its capability set. A combination the contract does not allow is
/// <c>INVALID_CONFIG</c>, never a silent demotion to a lower tier. .NET-only holder name: C# has no free functions.
/// </summary>
public static partial class EngineManifest
{
    /// <summary>Fixture names an engine may not shadow: the universal fixtures.</summary>
    private static readonly HashSet<string> ReservedFixtures =
    [
        "agent",
        "app",
        "screen",
        "context",
        "platform",
        "request",
        "services",
        "session",
    ];

    /// <summary>
    /// The methods an <c>@e2e-dev/core</c> session holds beside its fixtures. A session is one flat object, so a fixture may not take one of these
    /// names, now or when a control is added. Upstream's <c>SESSION_CONTROLS</c>.
    /// </summary>
    private static readonly string[] SessionControls = ["saveState", "setDefaultTimeout", "close"];

    /// <summary>A fixture name is lower-camel: a lower-case letter, then letters and digits.</summary>
    [GeneratedRegex("^[a-z][A-Za-z0-9]*$")]
    private static partial Regex FixtureNamePattern();

    /// <summary>
    /// Validates <paramref name="spec"/> and computes the engine's capability set. Throws <c>INVALID_CONFIG</c> for a declared combination the
    /// contract does not allow, naming the engine.
    /// </summary>
    public static EngineHandle DefineEngine(EngineSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        if (string.IsNullOrWhiteSpace(spec.Name))
        {
            throw new ConfigurationException("INVALID_CONFIG", "engine.name must be a non-empty string");
        }

        var name = spec.Name;
        if (string.IsNullOrWhiteSpace(spec.Version))
        {
            throw Invalid(
                name,
                "version must be a non-empty string; it is recorded in reports and keys saved sessions"
            );
        }

        if (string.IsNullOrWhiteSpace(spec.Platform))
        {
            throw Invalid(
                name,
                "platform must be a non-empty string: the platform label the engine drives, such as web, ios, or android"
            );
        }

        if (spec.Workers is { } workers && workers < 1)
        {
            throw Invalid(
                name,
                "workers must be a positive safe integer: the most workers the engine serves per target"
            );
        }

        var capabilities = new HashSet<string>(StringComparer.Ordinal);
        if (spec.Observe is not null)
        {
            capabilities.Add("observation");
        }

        if (spec.ReadStyle is not null)
        {
            if (!capabilities.Contains("observation"))
            {
                throw Invalid(name, "declares readStyle without observe: style targets are observation refs");
            }

            capabilities.Add("computed-style");
        }

        if (spec.Perform is not null)
        {
            if (!capabilities.Contains("observation"))
            {
                throw Invalid(name, "declares perform without observe: action targets are observation refs");
            }

            if (spec.Actions is null)
            {
                throw Invalid(name, "declares perform without actions: list the action kinds the surface honors");
            }

            capabilities.Add("actions");
        }
        else if (spec.Actions is not null)
        {
            throw Invalid(name, "declares actions without perform");
        }

        if (spec.Locate is not null)
        {
            if (!capabilities.Contains("observation"))
            {
                throw Invalid(name, "declares locate without observe: located nodes share the observation id space");
            }

            capabilities.Add("location");
        }

        if (spec.ViewportIntersection is not null)
        {
            if (!capabilities.Contains("location"))
            {
                throw Invalid(name, "declares viewportIntersection without locate: it measures located nodes");
            }

            capabilities.Add("viewport-intersection");
        }

        if (spec.PerformAt is not null)
        {
            if (!capabilities.Contains("observation"))
            {
                throw Invalid(name, "declares performAt without observe: a point is read off the observation pixels");
            }

            if (spec.PointerActions is null)
            {
                throw Invalid(
                    name,
                    "declares performAt without pointerActions: list the pointer action kinds the surface honors"
                );
            }

            capabilities.Add("pointer");
        }
        else if (spec.PointerActions is not null)
        {
            throw Invalid(name, "declares pointerActions without performAt");
        }

        if (spec.TapModifiers == true && !capabilities.Contains("actions"))
        {
            throw Invalid(
                name,
                "declares tapModifiers without perform: modifiers ride the tap actions perform receives"
            );
        }

        if (spec.SelectsDevice == true && spec.Prepare is null)
        {
            throw Invalid(name, "declares selectsDevice without prepare: prepare binds the device --device names");
        }

        if (spec.FullPageScreenshots == true && spec.Artifacts is null)
        {
            throw Invalid(
                name,
                "declares fullPageScreenshots without artifacts: the full page is an artifacts.screenshot option"
            );
        }

        if (spec.Isolation is not null && spec.Isolation is not (EngineIsolation.Attempt or EngineIsolation.Worker))
        {
            throw Invalid(name, $"isolation must be 'attempt' or 'worker', got \"{spec.Isolation}\"");
        }

        if (spec.Keyboard is not null && !capabilities.Contains("observation"))
        {
            throw Invalid(name, "declares keyboard without observe: the focused field is read off the observation");
        }

        // Declared kind lists are copied and checked, so the handle keeps the list the engine declared and nothing else.
        var actions = spec.Actions is null
            ? null
            : DeclaredKinds(name, "actions", spec.Actions, EngineActionKinds.KnownLocator);
        var pointerActions = spec.PointerActions is null
            ? null
            : DeclaredKinds(name, "pointerActions", spec.PointerActions, EngineActionKinds.Pointer);
        var declared = spec with { Actions = actions, PointerActions = pointerActions };

        if (spec.Fixtures is not null)
        {
            foreach (var fixture in spec.Fixtures.Keys)
            {
                if (!FixtureNamePattern().IsMatch(fixture))
                {
                    throw Invalid(name, $"fixture name \"{fixture}\" must be a lower-camel identifier");
                }

                if (ReservedFixtures.Contains(fixture))
                {
                    throw Invalid(name, $"fixture name \"{fixture}\" shadows a universal fixture");
                }

                if (SessionControls.Contains(fixture))
                {
                    throw Invalid(
                        name,
                        $"fixture name \"{fixture}\" is a method of every @e2e-dev/core session ({string.Join(", ", SessionControls)}); name the fixture something else"
                    );
                }

                capabilities.Add(fixture);
            }
        }

        if (spec.Keyboard is { } keyboard)
        {
            if (keyboard.Type is null)
            {
                throw Invalid(name, "keyboard.type must be a function");
            }

            if (keyboard.Press is null)
            {
                throw Invalid(name, "keyboard.press must be a function");
            }

            capabilities.Add("keyboard");
        }

        if (spec.Screens is { } screens)
        {
            if (!capabilities.Contains("observation"))
            {
                throw Invalid(name, "declares screens without observe: a screen is something to read");
            }

            if (screens.List is null)
            {
                throw Invalid(name, "screens.list must be a function");
            }

            if (screens.Activate is null)
            {
                throw Invalid(name, "screens.activate must be a function");
            }

            if (screens.Close is null)
            {
                throw Invalid(name, "screens.close must be a function");
            }

            capabilities.Add("screens");
        }

        if (spec.Members is { } members && members.Screen is not null && spec.Screens is null)
        {
            throw Invalid(name, "declares members.screen without screens: its members are per screen");
        }

        if (spec.State is { } state)
        {
            if (state.Capture is null)
            {
                throw Invalid(name, "state.capture must be a function");
            }

            if (state.Restore is null)
            {
                throw Invalid(name, "state.restore must be a function");
            }

            capabilities.Add("state");
        }

        if (spec.Artifacts is { } artifacts)
        {
            if (artifacts.Screenshot is null)
            {
                throw Invalid(name, "artifacts.screenshot must be a function");
            }

            if ((artifacts.StartVideo is null) != (artifacts.StopVideo is null))
            {
                throw Invalid(name, "artifacts.startVideo and stopVideo must be declared together");
            }

            capabilities.Add("artifacts");
        }

        if (spec.Secrets is not null)
        {
            // Each name is kept once, so the handle lists every secret the engine holds exactly once.
            declared = declared with { Secrets = [.. spec.Secrets.DistinctBy(secret => secret.Name)] };
        }

        return new EngineHandle(declared, capabilities);
    }

    /// <summary>True when <paramref name="value"/> is an engine handle built by <see cref="DefineEngine"/>.</summary>
    public static bool IsEngineHandle(object? value) => value is EngineHandle;

    /// <summary>Validates a declared kind list (<c>actions</c>, <c>pointerActions</c>): a non-empty list of known kinds, each once.</summary>
    private static IReadOnlyList<string> DeclaredKinds(
        string name,
        string member,
        IReadOnlyList<string> value,
        IReadOnlyList<string> known
    )
    {
        if (value.Count == 0)
        {
            throw Invalid(name, $"{member} must be a non-empty array of action kinds ({string.Join(", ", known)})");
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var kind in value)
        {
            if (!known.Contains(kind))
            {
                throw Invalid(
                    name,
                    $"{member} names unknown kind \"{kind}\"; expected one of {string.Join(", ", known)}"
                );
            }

            if (!seen.Add(kind))
            {
                throw Invalid(name, $"{member} lists \"{kind}\" twice");
            }
        }

        return value.ToArray();
    }

    private static ConfigurationException Invalid(string name, string detail) =>
        new("INVALID_CONFIG", $"engine \"{name}\": {detail}");

    /// <summary>The worker of an engine without <c>Start</c>: its handles declare nothing beside <c>Dispose</c>. Upstream's <c>startEmpty</c>.</summary>
    public static EngineWorker StartEmpty() =>
        new()
        {
            Open = _ => Task.FromResult(new EngineSessionHandle { Dispose = _ => Task.CompletedTask }),
            Dispose = _ => Task.CompletedTask,
        };

    /// <summary>
    /// Starts one worker of <paramref name="engine"/>: its <c>Start</c>, or the empty worker when it declares none.
    /// </summary>
    public static Task<EngineWorker> StartAsync<TWorkerData>(
        Engine<TWorkerData> engine,
        EngineStartOptions<TWorkerData> options
    )
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(options);
        return engine.Start is null ? Task.FromResult(StartEmpty()) : engine.Start(options);
    }
}

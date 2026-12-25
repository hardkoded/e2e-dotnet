// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;

namespace E2E.Engine;

/// <summary>
/// The per-context overrides a web launch accepts: the settings of <see cref="WebEngineOptions"/> that one client may change for itself, on
/// <c>LaunchOptions.Overrides</c> or <c>ContextOptions.Overrides</c>. Upstream's <c>WebLaunchOptions</c> (<c>packages/web/src/options.ts</c>).
/// </summary>
public sealed record WebLaunchOptions
{
    /// <summary>
    /// Launches a browser of this client's own, closed with it (<see langword="true"/>), or shares the worker's (<see langword="false"/>), instead
    /// of what <see cref="WebEngineOptions.DedicatedProcess"/> says. Needs a browser the engine launches.
    /// </summary>
    public bool? DedicatedProcess { get; init; }

    /// <summary>
    /// This client's viewport, in place of <see cref="WebEngineOptions.Viewport"/>. Set to <see langword="null"/> explicitly, it emulates no
    /// size, as <c>Viewport = null</c> does on the engine; left out, the engine's viewport stays. A side below 1 is <c>INVALID_ARGUMENT</c>.
    /// </summary>
    public WebViewport? Viewport
    {
        get;
        init
        {
            field = value;
            ViewportGiven = true;
        }
    }

    /// <summary>This client's locale, in place of <see cref="WebEngineOptions.Locale"/>: a BCP 47 tag such as <c>de-DE</c>.</summary>
    public string? Locale { get; init; }

    /// <summary>This client's IANA time zone, in place of <see cref="WebEngineOptions.TimezoneId"/>, such as <c>Europe/Berlin</c>.</summary>
    public string? TimezoneId { get; init; }

    /// <summary>Whether <see cref="Viewport"/> was set, null included. .NET-only: C# cannot tell a left-out property from <see langword="null"/>, which upstream's <c>viewport: null</c> needs.</summary>
    internal bool ViewportGiven { get; private init; }
}

public sealed partial class WebEngineAdapter
{
    private static readonly PropertyInfo[] s_optionProperties =
    [
        .. typeof(WebEngineOptions)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.CanRead && property.SetMethod is not null),
    ];

    /// <summary>
    /// The settings one client runs with: the engine's <paramref name="settings"/> with the client's <paramref name="overrides"/> laid over them,
    /// checked as the engine's own are. No overrides are the settings themselves. Upstream's <c>contextSettings</c>.
    /// </summary>
    /// <exception cref="TestException"><c>INVALID_ARGUMENT</c>: an override the web engine does not take, or one that is invalid.</exception>
    internal static WebEngineOptions ContextSettings(WebEngineOptions settings, object? overrides)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (overrides is null)
        {
            return settings;
        }

        if (overrides is not WebLaunchOptions launch)
        {
            Internal.Options.RejectUnknownOptions("web launch overrides", overrides, typeof(WebLaunchOptions));
            return settings;
        }

        var resolved = CopyOf(
            settings,
            launch.DedicatedProcess ?? settings.DedicatedProcess,
            launch.ViewportGiven ? launch.Viewport : settings.Viewport,
            launch.Locale ?? settings.Locale,
            launch.TimezoneId ?? settings.TimezoneId
        );
        ValidateContextOptions(resolved);
        return resolved;
    }

    private static WebEngineOptions CopyOf(
        WebEngineOptions source,
        bool dedicatedProcess,
        WebViewport? viewport,
        string? locale,
        string? timezoneId
    )
    {
        var copy = new WebEngineOptions();
        foreach (var property in s_optionProperties)
        {
            property.SetValue(copy, property.GetValue(source));
        }

        s_dedicatedProcess.SetValue(copy, dedicatedProcess);
        s_viewport.SetValue(copy, viewport);
        s_locale.SetValue(copy, locale);
        s_timezoneId.SetValue(copy, timezoneId);
        return copy;
    }

    private static readonly PropertyInfo s_dedicatedProcess = typeof(WebEngineOptions).GetProperty(
        nameof(WebEngineOptions.DedicatedProcess)
    )!;
    private static readonly PropertyInfo s_viewport = typeof(WebEngineOptions).GetProperty(
        nameof(WebEngineOptions.Viewport)
    )!;
    private static readonly PropertyInfo s_locale = typeof(WebEngineOptions).GetProperty(
        nameof(WebEngineOptions.Locale)
    )!;
    private static readonly PropertyInfo s_timezoneId = typeof(WebEngineOptions).GetProperty(
        nameof(WebEngineOptions.TimezoneId)
    )!;

    /// <summary>
    /// Checks the settings of one client: what a launch's overrides left them as. Upstream's <c>validateContextOptions</c> with <c>launch</c> set;
    /// the engine's own options are checked by <see cref="Validate(WebEngineOptions)"/> at config load.
    /// </summary>
    private static void ValidateContextOptions(WebEngineOptions options)
    {
        static TestException Invalid(string key, string message) =>
            new("INVALID_ARGUMENT", $"web launch overrides.{key} {message}");

        if (options.DedicatedProcess && (options.Connect is not null || options.Browser is not null))
        {
            throw Invalid("dedicatedProcess", "requires a local browser");
        }

        if (options.Locale is { } locale)
        {
            if (!IsLanguageTag(locale))
            {
                throw Invalid("locale", $"must be a BCP 47 language tag such as \"de-DE\", got \"{locale}\"");
            }

            if (
                options.Headers is { } headers
                && headers.Keys.Any(name => string.Equals(name, "accept-language", StringComparison.OrdinalIgnoreCase))
            )
            {
                throw Invalid("locale", "and an accept-language header in web({ headers }) conflict; set locale only");
            }
        }

        if (options.TimezoneId is { } timezoneId && !IsTimeZone(timezoneId))
        {
            throw Invalid("timezoneId", $"must be an IANA time zone such as \"Europe/Berlin\", got \"{timezoneId}\"");
        }

        if (options.Viewport is { } viewport && (viewport.Width < 1 || viewport.Height < 1))
        {
            throw Invalid("viewport", "must be { width, height } in whole pixels, each at least 1");
        }

        if (options.DeviceScaleFactor is not null && options.Viewport is null)
        {
            throw Invalid("viewport", "cannot be null when web({ deviceScaleFactor }) is set");
        }

        if (PersistentCreationProblem(options) is { } problem)
        {
            throw new TestException("INVALID_ARGUMENT", $"web launch overrides: {problem}");
        }
    }

    /// <summary>
    /// What a persistent context says about the options that need a newly created one, or null when there is none: a persistent context is
    /// never created by the engine, so headers, touchscreen, userAgent, locale, timezoneId and deviceScaleFactor have nothing to act on.
    /// A per-attempt lease rides the same persistent context as <c>reconnectEndpoint</c>, with the same limits.
    /// </summary>
    private static string? PersistentCreationProblem(WebEngineOptions options)
    {
        if (options.Connect?.ReconnectEndpoint is null && options.Browser?.Scope != BrowserProviderScope.Attempt)
        {
            return null;
        }

        var creationOptions = new (string Name, bool Set)[]
        {
            ("headers", options.Headers is not null),
            ("touchscreen", options.Touchscreen == true),
            ("userAgent", options.UserAgent is not null),
            ("locale", options.Locale is not null),
            ("timezoneId", options.TimezoneId is not null),
            ("deviceScaleFactor", options.DeviceScaleFactor is not null),
        }
            .Where(option => option.Set)
            .Select(option => option.Name)
            .ToList();
        if (creationOptions.Count == 0)
        {
            return null;
        }

        return PersistentMode(options.Connect?.ReconnectEndpoint is null ? options.Browser : null)
            + " uses a persistent context; "
            + string.Join(", ", creationOptions)
            + (creationOptions.Count == 1 ? " requires" : " require")
            + " a newly created context";
    }

    /// <summary>Whether <paramref name="locale"/> is a BCP 47 tag with a language other than <c>und</c>, which Chromium refuses.</summary>
    private static bool IsLanguageTag(string locale) =>
        LanguageTagPattern().Match(locale) is { Success: true } tag
        && !string.Equals(tag.Groups["language"].Value, "und", StringComparison.OrdinalIgnoreCase);
}

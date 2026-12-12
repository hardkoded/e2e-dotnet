// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using System.Text.Json;

namespace E2E.Bidi.Launch;

/// <summary>
/// What each browser launches with on a fresh profile: Chromium's switches and Firefox's preferences for an automated run (the sets
/// Playwright's launchers use), and the arguments that put the endpoint on a free port. Port of upstream's
/// <c>packages/bidi/src/launch/flags.ts</c>. .NET-only holder name: C# has no free functions.
/// </summary>
internal static class Flags
{
    /// <summary>
    /// The Chromium switches and disabled features an automated run launches with: no background throttling, no first-run UI, nothing the
    /// browser fetches or shows on its own. Upstream's <c>CHROMIUM_ARGS</c>.
    /// </summary>
    private static readonly string[] s_chromiumArgs =
    [
        "--disable-field-trial-config",
        "--disable-background-networking",
        "--disable-background-timer-throttling",
        "--disable-backgrounding-occluded-windows",
        "--disable-back-forward-cache",
        "--disable-breakpad",
        "--disable-client-side-phishing-detection",
        "--disable-component-extensions-with-background-pages",
        "--disable-component-update",
        "--no-default-browser-check",
        "--disable-default-apps",
        "--disable-dev-shm-usage",
        "--disable-extensions",
        "--allow-pre-commit-input",
        "--disable-hang-monitor",
        "--disable-ipc-flooding-protection",
        "--disable-popup-blocking",
        "--disable-prompt-on-repost",
        "--disable-renderer-backgrounding",
        "--force-color-profile=srgb",
        "--metrics-recording-only",
        "--no-first-run",
        "--password-store=basic",
        "--use-mock-keychain",
        "--no-service-autorun",
        "--disable-search-engine-choice-screen",
        "--disable-infobars",
    ];

    private static readonly string[] s_disabledFeatures =
    [
        "AvoidUnnecessaryBeforeUnloadCheckSync",
        "DestroyProfileOnBrowserClose",
        "DialMediaRouteProvider",
        "GlobalMediaControls",
        "HttpsUpgrades",
        "LensOverlay",
        "MediaRouter",
        "PaintHolding",
        "ThirdPartyStoragePartitioning",
        "BlockOriginHeaderModificationOnRedirect",
        "AvoidCorsURLLoaderRestartOnRedirect",
        "Translate",
        "AutoDeElevate",
        "OptimizationHints",
        "NetworkTimeServiceQuerying",
        "AimEnabled",
    ];

    /// <summary>The Firefox preferences an automated profile takes, beside the Remote Agent's recommended set, which it applies on start. Upstream's <c>FIREFOX_PREFS</c>.</summary>
    private static readonly (string Key, object Value)[] s_firefoxPrefs =
    [
        ("app.normandy.api_url", ""),
        ("app.update.checkInstallTime", false),
        ("app.update.disabledForTesting", true),
        ("apz.content_response_timeout", 60000),
        ("ui.useOverlayScrollbars", 0),
        ("network.protocol-handler.external-default", false),
        ("network.protocol-handler.external.mailto", false),
        ("browser.contentblocking.features.standard", "-tp,tpPrivate,cookieBehavior0,-cm,-fp"),
        ("browser.newtabpage.activity-stream.discoverystream.region-weather-config", ""),
        ("browser.newtabpage.activity-stream.newtabWallpapers.enabled", false),
        ("browser.newtabpage.activity-stream.newtabWallpapers.v2.enabled", false),
        ("browser.newtabpage.activity-stream.showSponsoredTopSites", false),
        ("browser.newtabpage.activity-stream.feeds.system.topstories", false),
        ("browser.newtabpage.enabled", false),
        ("browser.pagethumbnails.capturing_disabled", true),
        ("browser.safebrowsing.blockedURIs.enabled", false),
        ("browser.safebrowsing.downloads.enabled", false),
        ("browser.safebrowsing.malware.enabled", false),
        ("browser.safebrowsing.phishing.enabled", false),
        ("browser.search.update", false),
        ("browser.sessionstore.resume_from_crash", false),
        ("browser.shell.checkDefaultBrowser", false),
        ("browser.startup.homepage", "about:blank"),
        ("browser.startup.homepage_override.mstone", "ignore"),
        ("browser.startup.page", 0),
        ("browser.tabs.disableBackgroundZombification", false),
        ("browser.tabs.warnOnClose", false),
        ("browser.tabs.warnOnCloseOtherTabs", false),
        ("browser.tabs.warnOnOpen", false),
        ("browser.translations.automaticallyPopup", false),
        ("browser.uitour.enabled", false),
        ("browser.urlbar.suggest.searches", false),
        ("browser.warnOnQuit", false),
        ("datareporting.healthreport.service.enabled", false),
        ("datareporting.healthreport.uploadEnabled", false),
        ("datareporting.usage.uploadEnabled", false),
        ("datareporting.policy.dataSubmissionEnabled", false),
        ("datareporting.policy.dataSubmissionPolicyBypassNotification", true),
        ("toolkit.telemetry.reportingpolicy.firstRun", false),
        ("devtools.jsonview.enabled", false),
        ("dom.disable_open_during_load", false),
        ("dom.file.createInChild", true),
        ("dom.ipc.reportProcessHangs", false),
        ("dom.max_chrome_script_run_time", 0),
        ("dom.max_script_run_time", 0),
        ("dom.min_background_timeout_value", 0),
        ("dom.min_background_timeout_value_without_budget_throttling", 0),
        ("dom.timeout.enable_budget_timer_throttling", false),
        ("dom.security.https_first", false),
        ("extensions.autoDisableScopes", 0),
        ("extensions.enabledScopes", 5),
        ("extensions.getAddons.cache.enabled", false),
        ("extensions.installDistroAddons", false),
        ("extensions.update.enabled", false),
        ("extensions.update.notifyUser", false),
        ("focusmanager.testmode", true),
        ("general.useragent.updates.enabled", false),
        ("geo.provider.testing", true),
        ("geo.wifi.scan", false),
        ("hangmonitor.timeout", 0),
        ("layout.css.getBoxQuads.enabled", true),
        ("layout.testing.top-level-always-active", true),
        ("media.gmp-manager.updateEnabled", false),
        ("media.sanity-test.disabled", true),
        ("network.connectivity-service.enabled", false),
        ("network.cookie.sameSite.laxByDefault", false),
        ("network.http.prompt-temp-redirect", false),
        ("network.http.speculative-parallel-limit", 0),
        ("network.manage-offline-status", false),
        ("privacy.trackingprotection.enabled", false),
        ("security.certerrors.mitm.priming.enabled", false),
        ("security.fileuri.strict_origin_policy", false),
        ("security.notification_enable_delay", 0),
        ("signon.autofillForms", false),
        ("signon.rememberSignons", false),
        ("startup.homepage_welcome_url", "about:blank"),
        ("startup.homepage_welcome_url.additional", ""),
        ("toolkit.cosmeticAnimations.enabled", false),
        ("toolkit.startup.max_resumed_crashes", -1),
        ("remote.events.async.wheel.enabled", true),
        ("remote.events.async.mouse.enabled", true),
        ("remote.retry-on-abort", false),
        ("browser.sessionhistory.max_total_viewers", 0),
    ];

    /// <summary>The arguments Chromium launches with on <paramref name="profile"/>: the switches above, and its DevTools endpoint on a free port. Upstream's <c>chromiumArgs</c>.</summary>
    public static List<string> ChromiumArgs(string profile, bool headed, IReadOnlyList<string> extra)
    {
        List<string> args = [.. s_chromiumArgs, "--disable-features=" + string.Join(',', s_disabledFeatures)];
        args.Add("--enable-features=CDPScreenshotNewSurface");
        args.Add("--enable-unsafe-swiftshader");
        // As @e2e-dev/web defaults it: the sandbox stays on, except on Linux, where containers and CI runners often cannot start it.
        if (OperatingSystem.IsLinux())
        {
            args.Add("--no-sandbox");
        }

        args.Add("--remote-debugging-port=0");
        args.Add($"--user-data-dir={profile}");
        if (!headed)
        {
            args.Add("--headless");
            args.Add("--hide-scrollbars");
            args.Add("--mute-audio");
            args.Add(
                "--blink-settings=primaryHoverType=2,availableHoverTypes=2,primaryPointerType=4,availablePointerTypes=4"
            );
        }

        args.AddRange(extra);
        args.Add("about:blank");
        return args;
    }

    /// <summary>
    /// Writes the preferences above into <paramref name="profile"/> and returns the arguments Firefox launches with on it, its BiDi
    /// endpoint on a free port. Upstream's <c>firefoxArgs</c>.
    /// </summary>
    public static List<string> FirefoxArgs(string profile, bool headed, IReadOnlyList<string> extra)
    {
        var lines = new StringBuilder();
        foreach (var (key, value) in s_firefoxPrefs)
        {
            lines
                .Append("user_pref(")
                .Append(JsonSerializer.Serialize(key))
                .Append(", ")
                .Append(Literal(value))
                .Append(");\n");
        }

        File.WriteAllText(Path.Combine(profile, "user.js"), lines.ToString());
        List<string> args = ["--remote-debugging-port=0", "-profile", profile, "-no-remote"];
        args.Add(headed ? "--foreground" : "--headless");
        // On Windows firefox.exe hands off to the browser process and exits at once unless told to wait for it.
        if (OperatingSystem.IsWindows())
        {
            args.Add("-wait-for-browser");
        }

        args.AddRange(extra);
        args.Add("about:blank");
        return args;
    }

    private static string Literal(object value) =>
        value switch
        {
            bool flag => flag ? "true" : "false",
            string text => JsonSerializer.Serialize(text),
            _ => Convert.ToString(value, CultureInfo.InvariantCulture)!,
        };
}

// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Engine;

/// <summary>
/// Every selector engine the web engine registers, in a launched browser and in a CDP context alike (upstream's
/// <c>web/src/selector-engines.ts</c>).
/// </summary>
internal static class SelectorEngines
{
    /// <summary>
    /// The engines, each with the name selectors use, the source Playwright runs, and whether Playwright runs it in its utility world
    /// (a content script) instead of the page's main world. A content-script engine leaves the query it is in on Playwright's isolated
    /// side, whose DOM reads no getter the page defines; the port's main-world engines (<c>e2e-closed</c>, <c>e2e-read</c> and
    /// <c>e2e-state</c>) keep the query in the main world. Upstream <c>SELECTOR_ENGINES</c>, with the content-script choice .NET-only
    /// because Playwright picks the world from the engines a selector uses.
    /// </summary>
    public static readonly IReadOnlyList<(string Name, string Source, bool ContentScript)> All =
    [
        (PageScript.ClosedShadowSelectorEngine, PageScript.ClosedShadowSelectorEngineSource, false),
        (PageScript.SearchRootsSelectorEngine, PageScript.SearchRootsSelectorEngineSource, true),
        (LabelSelector.ExactLabelSelectorEngine, LabelSelector.ExactLabelSelectorEngineSource, true),
        (ReadSelector.ReadSelectorEngine, ReadSelector.ReadSelectorEngineSource, false),
        (ShownSelector.ShownSelectorEngine, ShownSelector.ShownSelectorEngineSource, true),
        // .NET-only: native checked and selected states for a role query (ReadSelector).
        (ReadSelector.NativeStateSelectorEngine, ReadSelector.NativeStateSelectorEngineSource, false),
        // .NET-only: a role's accessible name, past a display: contents shadow host and a shadowed ariaLabelledByElements (ReadSelector).
        (ReadSelector.RoleNameSelectorEngine, ReadSelector.RoleNameSelectorEngineSource, true),
    ];

    /// <summary>
    /// The .NET-only engines that run in Playwright's utility world (content scripts) instead of the page's main world: the
    /// element bridge <see cref="PageWorld"/> uses when a page declares classes that shadow built-ins.
    /// </summary>
    public static readonly IReadOnlyList<(string Name, string Source)> ContentScripts =
    [
        (PageWorld.StashSelectorEngine, PageWorld.StashSelectorEngineSource),
        (PageWorld.RefSelectorEngine, PageWorld.RefSelectorEngineSource),
    ];
}

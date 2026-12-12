// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.Versioning;
using E2E.Desktop.Win;

namespace E2E.Desktop.Tests.WindowsDriver;

/// <summary>Ported from the <c>tests</c> module of <c>crates/e2e-desktop-napi/src/win/actions/mod.rs</c>.</summary>
[SupportedOSPlatform("windows")]
public sealed class ActionsTests
{
    [WindowsOnlyFact]
    public void Posts_a_click_to_windows_own_button_classes_only()
    {
        Assert.True(Actions.Win32Button("Button"));
        Assert.True(Actions.Win32Button("WindowsForms10.BUTTON.app.0.141b42a_r6_ad1"));
        Assert.False(Actions.Win32Button("MyCustomButton"));
        Assert.False(Actions.Win32Button("ToolbarButtonHost"));
    }

    [WindowsOnlyFact]
    public void Scrolls_a_page_of_the_view_over_the_scrollable_range()
    {
        // Content of 2000 px in a 1000 px view: the view is half the content, and one page is the whole range.
        Assert.Equal(100.0, Actions.ScrollTarget(0.0, 50.0, 1.0));
        // Content of 4000 px in a 1000 px view: a page is a third of the 3000 px range.
        Assert.Equal(100.0 / 3.0, Actions.ScrollTarget(0.0, 25.0, 1.0), 1e-9);
        Assert.Equal(50.0 - (50.0 / 3.0), Actions.ScrollTarget(50.0, 25.0, -0.5), 1e-9);
        Assert.Equal(100.0, Actions.ScrollTarget(90.0, 25.0, 1.0));
        Assert.Equal(0.0, Actions.ScrollTarget(10.0, 25.0, -1.0));
        Assert.Equal(25.0, Actions.ScrollTarget(0.0, 0.0, 1.0));
    }

    [WindowsOnlyFact]
    public void Names_ui_automations_own_proxies_as_the_main_provider()
    {
        const string msaa =
            "[pid:14632,providerId:0x11D02D2 Main:Nested [pid:4872,providerId:0x11D02D2 Main(parent link):Microsoft: MSAA Proxy (unmanaged:UIAutomationCore.DLL)]; Nonclient:Microsoft: Non-Client Proxy (unmanaged:uiautomationcore.dll); Hwnd(parent link):Microsoft: HWND Proxy (unmanaged:uiautomationcore.dll)]";
        Assert.True(Actions.MainProviderIsProxy(msaa));
        const string win32 =
            "[pid:1,providerId:0x2 Main:Microsoft: Edit Proxy (unmanaged:uiautomationcore.dll); Hwnd(parent link):Microsoft: HWND Proxy (unmanaged:uiautomationcore.dll)]";
        Assert.True(Actions.MainProviderIsProxy(win32));
    }

    [WindowsOnlyFact]
    public void Leaves_an_apps_own_provider_alone()
    {
        const string wpf =
            "[pid:1,providerId:0x2 Main:Nested [pid:3,providerId:0x2 Main:WPF (managed:PresentationCore.dll)]; Hwnd(parent link):Microsoft: HWND Proxy (unmanaged:uiautomationcore.dll)]";
        Assert.False(Actions.MainProviderIsProxy(wpf));
        const string native =
            "[pid:1,providerId:0x2 Main:Nested [pid:3,providerId:0x2 Main:(unmanaged:Notepad.exe)]; Hwnd(parent link):Microsoft: HWND Proxy (unmanaged:uiautomationcore.dll)]";
        Assert.False(Actions.MainProviderIsProxy(native));
        Assert.False(Actions.MainProviderIsProxy(""));
    }
}

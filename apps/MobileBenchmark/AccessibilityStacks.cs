using Microsoft.Maui.Handlers;

namespace MobileBenchmark;

/// <summary>
/// Upstream's <c>accessible={true}</c> container: the platform view becomes one accessibility element, so VoiceOver
/// and TalkBack reach the whole screen as a single node (UiAutomator still lists the children on Android).
/// </summary>
public sealed class MergedStack : VerticalStackLayout;

/// <summary>
/// Upstream's <c>accessibilityElementsHidden</c> with <c>importantForAccessibility="no-hide-descendants"</c>: the platform
/// view and everything under it leave the operating system's accessibility tree.
/// </summary>
public sealed class HiddenStack : VerticalStackLayout;

/// <summary>Applies <see cref="MergedStack"/> and <see cref="HiddenStack"/> to their platform views.</summary>
internal static class AccessibilityStacks
{
    public static void Register()
    {
        VerticalStackLayoutHandler.Mapper.AppendToMapping(nameof(AccessibilityStacks), (handler, view) =>
        {
            if (view is not MergedStack and not HiddenStack)
            {
                return;
            }

            Apply(handler.PlatformView, merged: view is MergedStack);
        });
    }

#if ANDROID
    private static void Apply(Android.Views.View platformView, bool merged)
    {
        if (merged)
        {
            // A focusable group is one TalkBack stop, as React Native's accessible; a tool that lists every view (UiAutomator) still sees the children.
            platformView.Focusable = true;
            platformView.ImportantForAccessibility = Android.Views.ImportantForAccessibility.Yes;
            return;
        }

        platformView.ImportantForAccessibility = Android.Views.ImportantForAccessibility.NoHideDescendants;
    }
#elif IOS || MACCATALYST
    private static void Apply(UIKit.UIView platformView, bool merged)
    {
        if (merged)
        {
            // An accessibility element hides its subviews from VoiceOver, so the screen is one node.
            platformView.IsAccessibilityElement = true;
            return;
        }

        platformView.AccessibilityElementsHidden = true;
    }
#else
    private static void Apply(object platformView, bool merged) { }
#endif
}

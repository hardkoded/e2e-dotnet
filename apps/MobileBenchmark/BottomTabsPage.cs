namespace MobileBenchmark;

/// <summary>
/// The base of the three Bottom Tabs pages. The tab bar is a top-level Shell item, so the example list is not on the navigation
/// stack below it; the system Back button returns to the list explicitly.
/// </summary>
public abstract class BottomTabsPage : ContentPage
{
    protected override void OnAppearing()
    {
        base.OnAppearing();
#if IOS
        NameTheTabBarItems();
#endif
    }

#if IOS
    /// <summary>
    /// Gives the three Shell tab bar items their scenario test ids. MAUI does not map <c>ShellContent.AutomationId</c> onto the
    /// <c>UITabBarItem</c> on iOS, and the Shell has another tab bar controller for the home item, so the one whose tab bar
    /// holds the scenario's tabs is named on both its items and its platform buttons.
    /// </summary>
    private static void NameTheTabBarItems()
    {
        string[] ids = ["tab-home", "tab-feed", "tab-actions"];
        var current = Microsoft.Maui.ApplicationModel.Platform.GetCurrentUIViewController();
        var root = current?.View?.Window?.RootViewController ?? current;
        foreach (var tab in TabBarControllers(root))
        {
            if (tab.TabBar?.Items is not { Length: 3 } items)
            {
                continue;
            }

            for (var index = 0; index < items.Length; index++)
            {
                items[index].AccessibilityIdentifier = ids[index];
            }

            NameTabBarViews(tab.TabBar, ids);
            return;
        }
    }

    private static IEnumerable<UIKit.UITabBarController> TabBarControllers(UIKit.UIViewController? controller)
    {
        if (controller is null)
        {
            yield break;
        }

        if (controller is UIKit.UITabBarController tab)
        {
            yield return tab;
        }

        foreach (var child in controller.ChildViewControllers)
        {
            foreach (var found in TabBarControllers(child))
            {
                yield return found;
            }
        }

        foreach (var found in TabBarControllers(controller.PresentedViewController))
        {
            yield return found;
        }
    }

    /// <summary>Names the tab bar's own buttons too: XCUITest reads the button view's identifier, which a tab bar item does not always set.</summary>
    private static void NameTabBarViews(UIKit.UIView view, string[] ids)
    {
        var labels = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Home"] = ids[0],
            ["Feed (3)"] = ids[1],
            ["Actions"] = ids[2],
        };
        if (view.AccessibilityLabel is { } label && labels.TryGetValue(label, out var id))
        {
            view.AccessibilityIdentifier = id;
        }

        foreach (var child in view.Subviews)
        {
            NameTabBarViews(child, ids);
        }
    }
#endif

    protected override bool OnBackButtonPressed()
    {
        _ = Shell.Current.GoToAsync("//ExampleList");
        return true;
    }
}

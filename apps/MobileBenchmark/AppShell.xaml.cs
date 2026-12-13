namespace MobileBenchmark;

public partial class AppShell : Shell
{
    public AppShell()
    {
        InitializeComponent();
        Routing.RegisterRoute(nameof(ControlInventory), typeof(ControlInventory));
        Routing.RegisterRoute(nameof(LoginForm), typeof(LoginForm));
        Routing.RegisterRoute(nameof(SequentialOnboarding), typeof(SequentialOnboarding));
        Routing.RegisterRoute(nameof(HugeVirtualizedList), typeof(HugeVirtualizedList));
        Routing.RegisterRoute(nameof(InfiniteScrollList), typeof(InfiniteScrollList));
        Routing.RegisterRoute(nameof(ProductCatalog), typeof(ProductCatalog));
        Routing.RegisterRoute(nameof(Gestures), typeof(Gestures));
        Routing.RegisterRoute(nameof(StickyChrome), typeof(StickyChrome));
        Routing.RegisterRoute(nameof(AsyncStates), typeof(AsyncStates));
        Routing.RegisterRoute(nameof(WebViewAccessibility), typeof(WebViewAccessibility));
    }
}

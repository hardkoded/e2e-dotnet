namespace MobileBenchmark;

public partial class AppShell : Shell
{
    public AppShell()
    {
        InitializeComponent();
        // Upstream's Stack Transitions: a tab bar whose tabs each hold a stack, reached by the absolute route //StackTransitions.
        Items.Add(
            new TabBar
            {
                Route = "StackTransitions",
                Items =
                {
                    new ShellContent
                    {
                        Title = "Steps",
                        AutomationId = "tab-steps",
                        Route = "Steps",
                        ContentTemplate = new DataTemplate(() => new StackStepOne("stack")),
                    },
                    new ShellContent
                    {
                        Title = "Plain",
                        AutomationId = "tab-plain",
                        Route = "Plain",
                        ContentTemplate = new DataTemplate(() => new StackStepOne("plain")),
                    },
                },
            }
        );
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
        Routing.RegisterRoute(nameof(ModalFlow), typeof(ModalFlow));
        Routing.RegisterRoute(nameof(TextInputs), typeof(TextInputs));
        Routing.RegisterRoute(nameof(DebouncedSearch), typeof(DebouncedSearch));
        Routing.RegisterRoute(nameof(ErrorRecovery), typeof(ErrorRecovery));
        Routing.RegisterRoute(nameof(ChoiceControls), typeof(ChoiceControls));
        Routing.RegisterRoute(nameof(BrokenAccessibility), typeof(BrokenAccessibility));
        Routing.RegisterRoute(nameof(VisionOnly), typeof(VisionOnly));
        Routing.RegisterRoute(nameof(FlattenedForm), typeof(FlattenedForm));
        Routing.RegisterRoute(nameof(FlattenedLogin), typeof(FlattenedLogin));
        Routing.RegisterRoute(nameof(PermissionPrompt), typeof(PermissionPrompt));
        Routing.RegisterRoute(nameof(PhotoPicker), typeof(PhotoPicker));
        Routing.RegisterRoute(nameof(ApplePay), typeof(ApplePay));
        Routing.RegisterRoute(nameof(ApplePayBillingAddress), typeof(ApplePayBillingAddress));
        Routing.RegisterRoute(nameof(TapAfterScroll), typeof(TapAfterScroll));
    }
}

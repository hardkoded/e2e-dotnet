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
        Routing.RegisterRoute(nameof(ModalFlow), typeof(ModalFlow));
        Routing.RegisterRoute(nameof(BottomTabs), typeof(BottomTabs));
        Routing.RegisterRoute(nameof(TextInputs), typeof(TextInputs));
        Routing.RegisterRoute(nameof(DebouncedSearch), typeof(DebouncedSearch));
        Routing.RegisterRoute(nameof(ErrorRecovery), typeof(ErrorRecovery));
        Routing.RegisterRoute(nameof(ChoiceControls), typeof(ChoiceControls));
    }
}

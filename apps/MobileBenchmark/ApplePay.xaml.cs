namespace MobileBenchmark;

/// <summary>Upstream's Apple Pay scenario: the agent starts the payment and authorizes it inside the PassKit sheet, which is invisible to the app's own accessibility tree. Dismissing the sheet without paying surfaces a retryable canceled state. iOS only.</summary>
public partial class ApplePay : ContentPage
{
    public ApplePay()
    {
        InitializeComponent();
    }

    /// <summary>Presents the PassKit payment sheet and records the outcome.</summary>
    private async void OnPay(object? sender, EventArgs e)
    {
        Pay.IsEnabled = false;
        Pay.Text = "Waiting for Apple Pay…";
        Canceled.IsVisible = false;
        Failure.IsVisible = false;
        try
        {
            var result = await ApplePayLab.PresentPaymentSheetAsync();
            if (result.Status == PaymentSheetStatus.Authorized)
            {
                Order.IsVisible = false;
                Done.IsVisible = true;
            }
            else
            {
                Canceled.IsVisible = true;
            }
        }
        catch (Exception error)
        {
            Failure.Text = error.Message;
            Failure.IsVisible = true;
        }
        finally
        {
            Pay.IsEnabled = true;
            Pay.Text = " Pay";
        }
    }
}

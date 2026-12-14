namespace MobileBenchmark;

/// <summary>Upstream's Apple Pay Billing Address scenario: PassKit refuses to authorize until a billing postal address is set, so the agent fills the address form inside the sheet from vision, then authorizes. The success screen echoes the authorized billing ZIP. iOS only.</summary>
public partial class ApplePayBillingAddress : ContentPage
{
    public ApplePayBillingAddress()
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
            var result = await ApplePayLab.PresentPaymentSheetAsync(requireBillingAddress: true);
            if (result.Status == PaymentSheetStatus.Authorized)
            {
                BillingZip.Text = $"Billing ZIP: {result.BillingPostalCode ?? "missing"}";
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

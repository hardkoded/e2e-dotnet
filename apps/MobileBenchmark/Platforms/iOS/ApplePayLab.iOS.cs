using Foundation;
using PassKit;

namespace MobileBenchmark;

internal static partial class ApplePayLab
{
    private static Sheet? s_current;

    private static Task<PaymentSheetResult> PresentOnIos(bool requireBillingAddress)
    {
        if (s_current is not null)
        {
            throw new InvalidOperationException("The Apple Pay sheet is already presented.");
        }

        var request = new PKPaymentRequest
        {
            MerchantIdentifier = "merchant.dev.e2e.benchmark",
            SupportedNetworks = [PKPaymentNetwork.Visa, PKPaymentNetwork.MasterCard, PKPaymentNetwork.Amex],
            MerchantCapabilities = PKMerchantCapability.ThreeDS,
            CountryCode = "US",
            CurrencyCode = "USD",
            PaymentSummaryItems =
            [
                PKPaymentSummaryItem.Create("Trail Mix 500 g", new NSDecimalNumber("6.99")),
                PKPaymentSummaryItem.Create("Rush delivery", new NSDecimalNumber("2.00")),
                PKPaymentSummaryItem.Create("TA Benchmark", new NSDecimalNumber("8.99")),
            ],
        };
        if (requireBillingAddress)
        {
            request.RequiredBillingContactFields = new NSSet<NSString>(PKContactFields.PostalAddress);
        }

        var sheet = new Sheet(request);
        s_current = sheet;
        return sheet.PresentAsync();
    }

    /// <summary>One presentation. Maps to upstream's <c>ApplePaySheetController</c>.</summary>
    private sealed class Sheet : PKPaymentAuthorizationControllerDelegate
    {
        private readonly PKPaymentAuthorizationController _controller;
        private readonly TaskCompletionSource<PaymentSheetResult> _result = new(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        private bool _authorized;
        private string? _billingPostalCode;

        public Sheet(PKPaymentRequest request)
        {
            _controller = new PKPaymentAuthorizationController(request) { Delegate = this };
        }

        public Task<PaymentSheetResult> PresentAsync()
        {
            _controller.Present(presented =>
            {
                if (!presented)
                {
                    s_current = null;
                    _result.TrySetException(
                        new InvalidOperationException(
                            "The Apple Pay sheet could not be presented. Check the in-app-payments entitlement."
                        )
                    );
                }
            });
            return _result.Task;
        }

        public override void DidAuthorizePayment(
            PKPaymentAuthorizationController controller,
            PKPayment payment,
            Action<PKPaymentAuthorizationResult> completion
        )
        {
            _authorized = true;
            _billingPostalCode = payment.BillingContact?.PostalAddress?.PostalCode;
            completion(new PKPaymentAuthorizationResult(PKPaymentAuthorizationStatus.Success, null));
        }

        public override void DidFinish(PKPaymentAuthorizationController controller) =>
            controller.Dismiss(() =>
            {
                s_current = null;
                _result.TrySetResult(
                    new PaymentSheetResult(
                        _authorized ? PaymentSheetStatus.Authorized : PaymentSheetStatus.Dismissed,
                        _billingPostalCode
                    )
                );
            });
    }
}

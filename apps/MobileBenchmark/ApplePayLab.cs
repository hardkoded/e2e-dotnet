namespace MobileBenchmark;

/// <summary>How a payment sheet ended: authorized, or closed without paying.</summary>
internal enum PaymentSheetStatus
{
    Authorized,
    Dismissed,
}

/// <summary>What <see cref="ApplePayLab.PresentPaymentSheetAsync"/> resolves with. Maps to upstream's <c>PaymentSheetResult</c>.</summary>
internal sealed record PaymentSheetResult(PaymentSheetStatus Status, string? BillingPostalCode);

/// <summary>
/// Presents the PassKit payment sheet, which renders out of process and is invisible to the app's own accessibility tree.
/// Maps to upstream's <c>modules/apple-pay-lab</c> (<c>index.ts</c> and <c>ApplePayLabModule.swift</c>). iOS only.
/// </summary>
internal static partial class ApplePayLab
{
    /// <summary>
    /// Presents the sheet and resolves with the outcome: <see cref="PaymentSheetStatus.Authorized"/> once the payment is
    /// confirmed (with the billing postal code when one was required), or <see cref="PaymentSheetStatus.Dismissed"/> when the
    /// sheet is closed without paying.
    /// </summary>
    public static Task<PaymentSheetResult> PresentPaymentSheetAsync(bool requireBillingAddress = false) =>
#if IOS
        PresentOnIos(requireBillingAddress);
#else
        throw new PlatformNotSupportedException("Apple Pay is available only on iOS.");
#endif
}

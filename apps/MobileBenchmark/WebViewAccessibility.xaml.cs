namespace MobileBenchmark;

/// <summary>
/// Upstream's WebView Accessibility scenario: a deterministic HTML page whose semantics project into the native accessibility
/// tree. The coupon code is read from the page, typed into its text field, the checkbox toggled and the button pressed. The
/// page reports a valid coupon to the app by navigating to an <c>app://coupon-applied</c> URL, which stands in for upstream's
/// <c>window.ReactNativeWebView.postMessage</c>.
/// </summary>
public partial class WebViewAccessibility : ContentPage
{
    private const string ExpectedCoupon = "TA-BENCH-50";

    private static readonly string FixtureHtml = $$"""
        <!DOCTYPE html>
        <html lang="en">
        <head>
        <meta name="viewport" content="width=device-width, initial-scale=1" />
        <style>
          body { font-family: -apple-system, Roboto, sans-serif; margin: 24px; font-size: 18px; }
          h1 { font-size: 24px; }
          label { display: block; margin-top: 16px; }
          input[type="text"] { font-size: 18px; padding: 8px; width: 90%; margin-top: 4px; }
          .checkbox-row { margin-top: 16px; }
          button { font-size: 18px; padding: 12px 24px; margin-top: 24px; }
          .error { color: #b00020; margin-top: 12px; }
        </style>
        </head>
        <body>
          <h1>Checkout coupon</h1>
          <p>Your coupon code is</p>
          <p><strong id="coupon">{{ExpectedCoupon}}</strong></p>
          <label for="coupon-input">Coupon code</label>
          <input id="coupon-input" type="text" autocomplete="off" autocapitalize="characters" />
          <div class="checkbox-row">
            <input id="terms" type="checkbox" />
            <label for="terms" style="display:inline">I accept the terms</label>
          </div>
          <button id="apply" type="button">Apply coupon</button>
          <p id="feedback" class="error" role="alert"></p>
          <script>
            document.getElementById('apply').addEventListener('click', function () {
              var code = document.getElementById('coupon-input').value.trim();
              var terms = document.getElementById('terms').checked;
              var feedback = document.getElementById('feedback');
              if (code !== '{{ExpectedCoupon}}') {
                feedback.textContent = 'Invalid coupon code';
                return;
              }
              if (!terms) {
                feedback.textContent = 'You must accept the terms';
                return;
              }
              feedback.textContent = '';
              window.location.href = 'app://coupon-applied?code=' + encodeURIComponent(code);
            });
          </script>
        </body>
        </html>
        """;

    public WebViewAccessibility()
    {
        InitializeComponent();
        Browser.Source = new HtmlWebViewSource { Html = FixtureHtml };
    }

    /// <summary>Receives the page's message and flips the native success state once the right coupon was applied inside the web view.</summary>
    private void OnNavigating(object? sender, WebNavigatingEventArgs e)
    {
        if (!Uri.TryCreate(e.Url, UriKind.Absolute, out var uri) || uri.Scheme != "app")
        {
            return;
        }

        e.Cancel = true;
        var code = System.Web.HttpUtility.ParseQueryString(uri.Query)["code"];
        if (uri.Host == "coupon-applied" && code == ExpectedCoupon)
        {
            Status.IsVisible = false;
            Success.IsVisible = true;
        }
    }
}

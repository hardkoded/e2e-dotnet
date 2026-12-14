namespace MobileBenchmark;

/// <summary>
/// Upstream's Sticky Chrome Target scenario: an off-screen target under sticky chrome. The accept button sits about three
/// screens down in a plain scroll, and the footer's Continue button is a decoy until the terms are accepted.
/// </summary>
public partial class StickyChrome : ContentPage
{
    private const int SectionCount = 14;

    private readonly Button _accept;
    private bool _accepted;

    public StickyChrome()
    {
        InitializeComponent();
        for (var section = 1; section <= SectionCount; section++)
        {
            Sections.Add(
                new VerticalStackLayout
                {
                    Spacing = 4,
                    Children =
                    {
                        new Label
                        {
                            Text = $"Section {section}",
                            FontSize = 15,
                            FontAttributes = FontAttributes.Bold,
                        },
                        new Label
                        {
                            Text =
                                $"Deterministic agreement paragraph {section} of {SectionCount}. Nothing in this section is actionable; it only adds scroll distance between the top of the screen and the accept button.",
                            FontSize = 14,
                            TextColor = Color.FromArgb("#444444"),
                        },
                    },
                }
            );
        }

        _accept = new Button
        {
            AutomationId = "accept-terms",
            Text = "Accept terms",
            BackgroundColor = Color.FromArgb("#2a9d2a"),
            TextColor = Colors.White,
        };
        _accept.Clicked += OnAccept;
        Sections.Add(_accept);
    }

    private void OnAccept(object? sender, EventArgs e)
    {
        _accepted = true;
        _accept.Text = "Terms accepted ✓";
        _accept.BackgroundColor = Color.FromArgb("#1d7a1d");
        Continue.BackgroundColor = Colors.Black;
        FooterError.IsVisible = false;
    }

    private void OnContinue(object? sender, EventArgs e)
    {
        if (_accepted)
        {
            Success.IsVisible = true;
            Content.IsVisible = false;
            Footer.IsVisible = false;
        }
        else
        {
            FooterError.IsVisible = true;
        }
    }
}

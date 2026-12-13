namespace MobileBenchmark;

/// <summary>
/// Upstream's Sticky Chrome Target scenario: the agreement is a plain scrolling page, so the accept
/// button is in the tree off-screen from the first snapshot, under a sticky footer whose Continue
/// button stays a decoy until the terms are accepted.
/// </summary>
public partial class StickyChrome : ContentPage
{
    private const int SectionCount = 14;

    private bool _accepted;

    public StickyChrome()
    {
        InitializeComponent();
        for (var section = 1; section <= SectionCount; section++)
        {
            var block = new VerticalStackLayout { Spacing = 4 };
            block.Children.Add(
                new Label
                {
                    Text = $"Section {section}",
                    FontSize = 15,
                    FontAttributes = FontAttributes.Bold,
                }
            );
            block.Children.Add(
                new Label
                {
                    Text =
                        $"Deterministic agreement paragraph {section} of {SectionCount}. Nothing in this section is actionable; it only adds scroll distance between the top of the screen and the accept button.",
                    FontSize = 14,
                    TextColor = Color.FromArgb("#444444"),
                }
            );
            Sections.Children.Add(block);
        }
    }

    private void OnAcceptClicked(object? sender, EventArgs e)
    {
        _accepted = true;
        AcceptButton.Text = "Terms accepted ✓";
        SemanticProperties.SetDescription(AcceptButton, "Terms accepted ✓");
        FooterError.IsVisible = false;
    }

    private void OnContinueClicked(object? sender, EventArgs e)
    {
        if (_accepted)
        {
            Content.IsVisible = false;
            Success.IsVisible = true;
        }
        else
        {
            FooterError.IsVisible = true;
        }
    }
}

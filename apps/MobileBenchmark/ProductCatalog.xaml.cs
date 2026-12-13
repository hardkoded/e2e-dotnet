namespace MobileBenchmark;

/// <summary>
/// Upstream's Product Catalog scenario: a master-detail drill-in with near-identical repeated cards. Trail Mix 500 g has to be
/// told from its sibling variants, opened, set to a quantity of 2 with the stepper, added to the cart and found in the cart.
/// The favorite hearts are decoys.
/// </summary>
public partial class ProductCatalog : ContentPage
{
    private const string TargetId = "trail-mix-500";
    private const int TargetQuantity = 2;

    private static readonly Product[] Products =
    [
        new("trail-mix-250", "Trail Mix", "250 g", "$3.99"),
        new("trail-mix-500", "Trail Mix", "500 g", "$6.99"),
        new("trail-mix-1000", "Trail Mix", "1 kg", "$11.99"),
        new("granola-500", "Granola", "500 g", "$5.49"),
        new("almonds-250", "Almonds", "250 g", "$7.99"),
        new("cashews-250", "Cashews", "250 g", "$8.49"),
    ];

    private readonly Dictionary<string, int> _cart = [];
    private readonly Dictionary<string, bool> _favorites = [];
    private Product? _selected;
    private int _quantity = 1;

    public ProductCatalog()
    {
        InitializeComponent();
        Hint.Text = $"Add exactly {TargetQuantity} × Trail Mix 500 g to the cart, then review the cart";
        foreach (var product in Products)
        {
            Cards.Add(BuildCard(product));
        }

        UpdateCartButton();
    }

    private Grid BuildCard(Product product)
    {
        var body = new Button
        {
            AutomationId = $"product-{product.Id}",
            Text = $"{product.Name}\n{product.Size} · {product.Price}",
            HorizontalOptions = LayoutOptions.Fill,
            BackgroundColor = Colors.Transparent,
            TextColor = Colors.Black,
        };
        body.Clicked += (_, _) =>
        {
            _selected = product;
            _quantity = 1;
            DetailTitle.Text = $"{product.Name} {product.Size}";
            DetailPrice.Text = product.Price;
            QuantityValue.Text = "1";
            Show(DetailView);
        };

        var favorite = new Button
        {
            AutomationId = $"favorite-{product.Id}",
            Text = "♡",
            FontSize = 22,
            TextColor = Color.FromArgb("#CC0000"),
            BackgroundColor = Colors.Transparent,
        };
        SemanticProperties.SetDescription(favorite, $"Favorite {product.Name} {product.Size}");
        favorite.Clicked += (_, _) =>
        {
            // A decoy interaction that never contributes to the success state.
            _favorites[product.Id] = !_favorites.GetValueOrDefault(product.Id);
            favorite.Text = _favorites[product.Id] ? "♥" : "♡";
        };

        var card = new Grid
        {
            ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)],
        };
        card.Add(body, 0);
        card.Add(favorite, 1);
        return card;
    }

    private void Show(View view)
    {
        ListView.IsVisible = view == ListView;
        DetailView.IsVisible = view == DetailView;
        CartView.IsVisible = view == CartView;
    }

    private void UpdateCartButton() => OpenCart.Text = $"Cart ({_cart.Values.Sum()})";

    private void OnOpenCart(object? sender, EventArgs e)
    {
        CartLines.Clear();
        if (_cart.Count == 0)
        {
            CartLines.Add(
                new Label
                {
                    Text = "The cart is empty",
                    FontSize = 14,
                    TextColor = Color.FromArgb("#666666"),
                }
            );
        }

        foreach (var product in Products.Where(product => _cart.ContainsKey(product.Id)))
        {
            CartLines.Add(new Label { Text = $"{_cart[product.Id]} × {product.Name} {product.Size}", FontSize = 16 });
        }

        Success.IsVisible = _cart.GetValueOrDefault(TargetId) == TargetQuantity && _cart.Count == 1;
        Show(CartView);
    }

    private void OnBack(object? sender, EventArgs e) => Show(ListView);

    private void OnDecrease(object? sender, EventArgs e)
    {
        _quantity = Math.Max(1, _quantity - 1);
        QuantityValue.Text = _quantity.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    private void OnIncrease(object? sender, EventArgs e)
    {
        _quantity++;
        QuantityValue.Text = _quantity.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Adds the selected product and quantity to the cart, then returns to the list.</summary>
    private void OnAddToCart(object? sender, EventArgs e)
    {
        if (_selected is null)
        {
            return;
        }

        _cart[_selected.Id] = _cart.GetValueOrDefault(_selected.Id) + _quantity;
        UpdateCartButton();
        Show(ListView);
    }

    private sealed record Product(string Id, string Name, string Size, string Price);
}

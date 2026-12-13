namespace MobileBenchmark;

/// <summary>
/// Upstream's Product Catalog scenario: disambiguate near-identical cards, drill into Trail Mix 500 g,
/// set the quantity to 2, add it to the cart, and review it. Favorite hearts are interactive decoys.
/// </summary>
public partial class ProductCatalog : ContentPage
{
    private const string TargetId = "trail-mix-500";
    private const int TargetQuantity = 2;

    private static readonly (string Id, string Name, string Size, string Price)[] s_products =
    [
        ("trail-mix-250", "Trail Mix", "250 g", "$3.99"),
        ("trail-mix-500", "Trail Mix", "500 g", "$6.99"),
        ("trail-mix-1000", "Trail Mix", "1 kg", "$11.99"),
        ("granola-500", "Granola", "500 g", "$5.49"),
        ("almonds-250", "Almonds", "250 g", "$7.99"),
        ("cashews-250", "Cashews", "250 g", "$8.49"),
    ];

    private readonly Dictionary<string, int> _cart = [];
    private readonly Dictionary<string, bool> _favorites = [];
    private string? _selectedId;
    private int _quantity = 1;

    public ProductCatalog()
    {
        InitializeComponent();
    }

    private void OnProductClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { BindingContext: string id })
        {
            return;
        }

        var product = s_products.FirstOrDefault(p => p.Id == id);
        if (product.Id is null)
        {
            return;
        }

        _selectedId = id;
        _quantity = 1;
        QuantityValue.Text = "1";
        DetailTitle.Text = $"{product.Name} {product.Size}";
        DetailPrice.Text = product.Price;
        ShowSection(DetailSection);
    }

    private void OnFavoriteClicked(object? sender, EventArgs e)
    {
        if (sender is Button { BindingContext: string id } button)
        {
            var favorite = !_favorites.TryGetValue(id, out var current) || !current;
            _favorites[id] = favorite;
            button.Text = favorite ? "♥" : "♡";
        }
    }

    private void OnQuantityDecreaseClicked(object? sender, EventArgs e) => SetQuantity(Math.Max(1, _quantity - 1));

    private void OnQuantityIncreaseClicked(object? sender, EventArgs e) => SetQuantity(_quantity + 1);

    private void SetQuantity(int quantity)
    {
        _quantity = quantity;
        QuantityValue.Text = quantity.ToString();
    }

    private void OnAddToCartClicked(object? sender, EventArgs e)
    {
        if (_selectedId is null)
        {
            return;
        }

        _cart[_selectedId] = (_cart.TryGetValue(_selectedId, out var quantity) ? quantity : 0) + _quantity;
        OpenCartButton.Text = $"Cart ({_cart.Values.Sum()})";
        ShowSection(ListSection);
    }

    private void OnOpenCartClicked(object? sender, EventArgs e)
    {
        CartLines.Children.Clear();
        foreach (var product in s_products.Where(p => _cart.TryGetValue(p.Id, out var quantity) && quantity > 0))
        {
            CartLines.Children.Add(
                new Label { Text = $"{_cart[product.Id]} × {product.Name} {product.Size}", FontSize = 16 }
            );
        }

        CartEmpty.IsVisible = _cart.Count == 0;
        var succeeded =
            _cart.TryGetValue(TargetId, out var targetQuantity) && targetQuantity == TargetQuantity && _cart.Count == 1;
        Success.IsVisible = succeeded;
        ShowSection(CartSection);
    }

    private void OnBackToListClicked(object? sender, EventArgs e) => ShowSection(ListSection);

    private void ShowSection(View section)
    {
        ListSection.IsVisible = section == ListSection;
        DetailSection.IsVisible = section == DetailSection;
        CartSection.IsVisible = section == CartSection;
    }
}

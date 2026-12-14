namespace MobileBenchmark;

/// <summary>
/// Upstream's Photo Picker scenario: the system photo picker, which runs out of process and never appears in the app's own
/// accessibility tree. The agent selects the seeded photo and lands back in the app with it attached.
/// </summary>
public partial class PhotoPicker : ContentPage
{
    public PhotoPicker()
    {
        InitializeComponent();
    }

    /// <summary>Opens the system photo picker and records the selected photo.</summary>
    private async void OnChoose(object? sender, EventArgs e)
    {
        Choose.IsEnabled = false;
        Choose.Text = "Opening…";
        try
        {
            var photo = await MediaPicker.Default.PickPhotoAsync();
            if (photo is null)
            {
                return;
            }

            Preview.Source = ImageSource.FromFile(photo.FullPath);
            Receipt.Text = $"Receipt attached: {photo.FileName}";
            Form.IsVisible = false;
            Attached.IsVisible = true;
        }
        finally
        {
            Choose.IsEnabled = true;
            Choose.Text = "Choose photo";
        }
    }
}

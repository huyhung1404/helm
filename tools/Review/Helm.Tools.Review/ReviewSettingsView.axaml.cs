using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Helm.Tools.Review;

/// <summary>Review's settings sheet: where a new item opens, and the question before deleting a temporary one.</summary>
public partial class ReviewSettingsView : UserControl
{
    public ReviewSettingsView() => InitializeComponent();

    public ReviewSettingsView(ReviewViewModel model) : this()
    {
        DataContext = model;
        SizePreview.FontSize = model.TextSize;
        foreach (var (label, size) in ReviewViewModel.TextSizes)
        {
            var button = new RadioButton
            {
                Classes = { "seg" },
                GroupName = "ReviewTextSize",
                Content = label,
                IsChecked = Math.Abs(model.TextSize - size) < 0.01,
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
                HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Center,
            };
            button.IsCheckedChanged += (_, _) =>
            {
                if (button.IsChecked != true) return;
                model.TextSize = size;
                SizePreview.FontSize = size;
            };
            SizeBar.Children.Add(button);
        }
    }

    public event Action? CloseRequested;

    private void Close_Click(object? sender, RoutedEventArgs e) => CloseRequested?.Invoke();
}

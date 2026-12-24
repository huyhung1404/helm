using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Helm.Tools.ClaudeEnv;

/// <summary>A planet to pick for a proxy.</summary>
public sealed record PlanetLook(int Look, string Name);

/// <summary>The profiles sheet (see the XAML). A token is typed in, never shown.</summary>
public partial class ProfilesView : UserControl
{
    private readonly IClaudeEnvBackend _backend;
    private EnvProfile? _editing;

    public ProfilesView() : this(new DemoClaudeEnvBackend())
    {
    }

    public ProfilesView(IClaudeEnvBackend backend)
    {
        _backend = backend;
        InitializeComponent();
        // The sun is the Claude account's.
        Looks.ItemsSource = Enumerable.Range(1, PlanetArt.Count - 1).Select(i => new PlanetLook(i, PlanetArt.NameOf(i))).ToList();
        Fill(null);
    }

    public event Action? CloseRequested;

    /// <summary>Shows the list again, and <paramref name="editing"/> in the form (null: an empty one, to add).</summary>
    private void Fill(EnvProfile? editing)
    {
        _editing = editing;
        List.ItemsSource = _backend.State.Profiles.Where(p => !p.IsAccount).ToList();
        var used = _backend.State.Profiles.Select(p => p.Look).ToHashSet();
        Looks.SelectedIndex = editing is not null ? editing.Look - 1 : Math.Max(0, Enumerable.Range(1, PlanetArt.Count - 1).ToList().FindIndex(i => !used.Contains(i)));
        FormTitle.Text = editing is null ? "Thêm proxy" : $"Sửa {editing.Name}";
        SaveButton.Content = editing is null ? "Thêm" : "Lưu";
        NameBox.Text = editing?.Name ?? "";
        UrlBox.Text = editing?.Variables.GetValueOrDefault(EnvPlan.BaseUrl) ?? "";
        TokenBox.Text = "";
        TokenBox.PlaceholderText = editing is null ? "" : "Để trống: giữ token đang có";
        Problem.IsVisible = false;
    }

    private void Edit_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: EnvProfile profile }) Fill(profile);
    }

    private void Delete_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: EnvProfile profile } button) return;
        var used = _backend.State.Projects.Count(p => p.ProfileId == profile.Id);
        var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        var delete = new MenuItem { Header = $"Xoá {profile.Name}" };
        delete.Click += async (_, _) => Finish(await _backend.DeleteProfileAsync(profile.Id));
        menu.Items.Add(delete);
        if (used > 0) menu.Items.Add(new MenuItem { Header = $"{used} dự án đang dùng sẽ chuyển về “Theo máy”.", IsEnabled = false });
        menu.ShowAt(button);
    }

    private async void Save_Click(object? sender, RoutedEventArgs e)
    {
        var (name, url, token) = (NameBox.Text?.Trim() ?? "", UrlBox.Text?.Trim() ?? "", TokenBox.Text?.Trim() ?? "");
        if (token.Length == 0) token = _editing?.Variables.GetValueOrDefault(EnvPlan.AuthToken) ?? "";
        Problem.Text = name.Length == 0 ? "Đặt tên cho proxy."
            : !Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http") ? "Địa chỉ phải bắt đầu bằng https:// hoặc http://."
            : token.Length == 0 ? "Nhập token." : "";
        Problem.IsVisible = Problem.Text.Length > 0;
        if (Problem.IsVisible) return;

        var variables = new Dictionary<string, string>(_editing?.Variables ?? new Dictionary<string, string>()) { [EnvPlan.BaseUrl] = url, [EnvPlan.AuthToken] = token };
        Finish(await _backend.SaveProfileAsync(new EnvProfile(_editing?.Id ?? Guid.NewGuid().ToString("n"), name, variables, Looks.SelectedIndex + 1)));
    }

    private void Finish(string? problem)
    {
        Fill(null);
        Problem.Text = problem ?? "";
        Problem.IsVisible = problem is not null;
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => CloseRequested?.Invoke();
}

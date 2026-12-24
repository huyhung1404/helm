using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Helm.Tools.ClaudeEnv;

/// <summary>A project to tick in the group sheet.</summary>
public sealed class ProjectPick(string folder, string name, string line, bool isPicked)
{
    public string Folder { get; } = folder;
    public string Name { get; } = name;
    public string Line { get; } = line;
    public bool IsPicked { get; set; } = isPicked;
}

/// <summary>The sheet that makes or changes one of the user's own groups (see the XAML).</summary>
public partial class GroupView : UserControl
{
    private readonly IClaudeEnvBackend _backend;
    private readonly string? _id;
    private readonly List<ProjectPick> _picks;

    public GroupView() : this(new DemoClaudeEnvBackend(), null)
    {
    }

    public GroupView(IClaudeEnvBackend backend, string? id)
    {
        (_backend, _id) = (backend, id);
        InitializeComponent();
        var group = backend.State.Projects.FirstOrDefault(p => p.IsMade && p.Folder == id);
        _picks = backend.State.Projects
            .SelectMany(p => p.IsMade
                ? p.Members.Select(m => new ProjectPick(m.Folder, m.Name, p == group ? m.Folder : $"Đang ở nhóm {p.Name}", p == group))
                : [new ProjectPick(p.Folder, p.Name, p.Folder, false)])
            .OrderByDescending(p => p.IsPicked).ThenBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        List.ItemsSource = _picks;
        Heading.Text = group is null ? "Gom nhóm" : $"Sửa nhóm {group.Name}";
        NameBox.Text = group?.Name ?? "";
        SaveButton.Content = group is null ? "Tạo nhóm" : "Lưu nhóm";
        DeleteButton.IsVisible = group is not null;
        Count();
    }

    public event Action? CloseRequested;

    private void Count() => CountLine.Text = $"DỰ ÁN · ĐÃ CHỌN {_picks.Count(p => p.IsPicked)}";

    private void Pick_Changed(object? sender, RoutedEventArgs e) => Count();

    private async void Save_Click(object? sender, RoutedEventArgs e) => await SaveAsync();

    internal async Task SaveAsync()
    {
        var name = NameBox.Text?.Trim() ?? "";
        var picked = _picks.Where(p => p.IsPicked).Select(p => p.Folder).ToList();
        Problem.Text = name.Length == 0 ? "Đặt tên cho nhóm." : picked.Count < 2 ? "Chọn ít nhất 2 dự án." : "";
        Problem.IsVisible = Problem.Text.Length > 0;
        if (Problem.IsVisible) return;
        await _backend.SaveGroupAsync(_id, name, picked);
        CloseRequested?.Invoke();
    }

    private async void Delete_Click(object? sender, RoutedEventArgs e)
    {
        await _backend.DeleteGroupAsync(_id!);
        CloseRequested?.Invoke();
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => CloseRequested?.Invoke();
}

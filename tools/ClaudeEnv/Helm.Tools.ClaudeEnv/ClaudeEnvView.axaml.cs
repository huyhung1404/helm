using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Helm.Core.Ui;

namespace Helm.Tools.ClaudeEnv;

/// <summary>The Env Switch page (see the XAML): "narrow" below 720 px; switching and the profiles in sheets over it.</summary>
public partial class ClaudeEnvView : UserControl
{
    private SheetHandle? _sheet;

    public ClaudeEnvView() : this(new ClaudeEnvViewModel(new DemoClaudeEnvBackend()))
    {
    }

    public ClaudeEnvView(ClaudeEnvViewModel model)
    {
        DataContext = model;
        InitializeComponent();
        void ShowScene() => Map.Show(model.Planets, model.Ships);
        model.SceneChanged += ShowScene;
        ShowScene();
        Map.ShipPicked += folder => OpenSwitch(folder);
        Map.ShipDropped += (folder, planet) => OpenSwitch(folder, planet);
        Map.PlanetPicked += id => model.Filter = model.Filter?.Id == id ? null : model.Backend.State.Profiles.FirstOrDefault(p => p.Id == id);
        IDisposable? watch = null;
        void Changed() => Dispatcher.UIThread.Post(model.Refresh);
        AttachedToVisualTree += (_, _) => { model.Backend.Changed += Changed; watch = model.Backend.Watch(); model.Refresh(); };
        DetachedFromVisualTree += (_, _) => { model.Backend.Changed -= Changed; watch?.Dispose(); _sheet?.Close(); _sheet = null; };
    }

    private ClaudeEnvViewModel Model => (ClaudeEnvViewModel)DataContext!;

    /// <summary>From the map: also when the project's card is filtered out.</summary>
    private void OpenSwitch(string folder, string? profileId = null)
    {
        (Model.Query, Model.Filter) = ("", null);
        if (Model.Projects.FirstOrDefault(p => p.Folder == folder) is { } row) OpenSwitch(row, profileId);
    }

    /// <param name="profileId">Already chosen in the sheet (a ship dropped on its planet); null: the one in use.</param>
    public void OpenSwitch(TargetRow target, string? profileId = null)
    {
        _sheet?.Close();
        var model = new SwitchModel(Model.Backend, target, profileId);
        var view = new SwitchView(model);
        // While it writes and restarts, the sheet stays: it is where the result shows.
        var sheet = Sheet.Show(this, view, width: 480, canClose: () => !model.IsBusy);
        SpaceSheet.DressLast(this);
        view.CloseRequested += () => sheet?.Close();
        view.EditGroupRequested += () => OpenGroup(model.MadeGroupId);
        _sheet = sheet;
    }

    /// <param name="id">The group to change; null: a new one.</param>
    public void OpenGroup(string? id = null)
    {
        _sheet?.Close();
        var view = new GroupView(Model.Backend, id);
        var sheet = Sheet.Show(this, view, width: 480);
        SpaceSheet.DressLast(this);
        view.CloseRequested += () => sheet?.Close();
        _sheet = sheet;
    }

    public void OpenProfiles()
    {
        _sheet?.Close();
        var view = new ProfilesView(Model.Backend);
        var sheet = Sheet.Show(this, view, width: 480);
        SpaceSheet.DressLast(this);
        view.CloseRequested += () => sheet?.Close();
        _sheet = sheet;
    }

    private void Row_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: TargetRow row }) OpenSwitch(row);
    }

    private void Group_Click(object? sender, RoutedEventArgs e) => OpenGroup();

    private void Pc_Click(object? sender, RoutedEventArgs e) => OpenSwitch(Model.Pc);

    private void ClearFilter_Click(object? sender, RoutedEventArgs e) => Model.Filter = null;

    /// <summary>Cards rise into place one after another.</summary>
    private void Cards_ContainerPrepared(object? sender, ContainerPreparedEventArgs e)
    {
        var (card, step) = (e.Container, Math.Min(e.Index, 8));
        Dispatcher.UIThread.Post(() => Motion.SlideFrom(card, 0, 26 + step * 16, TimeSpan.FromMilliseconds(280 + step * 55)), DispatcherPriority.Loaded);
    }

    private void Profiles_Click(object? sender, RoutedEventArgs e) => OpenProfiles();

    private async void Add_Click(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;
        var picked = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Thư mục dự án", AllowMultiple = false });
        if (picked.FirstOrDefault()?.TryGetLocalPath() is { } path) Model.Backend.AddProject(path);
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        var narrow = e.NewSize.Width < 720;
        Classes.Set("narrow", narrow);
        Page.Margin = narrow ? new Thickness(16, 18, 16, 28) : new Thickness(40, 28, 40, 40);
        Page.Tag = narrow ? 1 : e.NewSize.Width < 1240 ? 2 : 3;
        Grid.SetRow(Actions, narrow ? 1 : 0);
        Grid.SetColumn(Actions, narrow ? 0 : 1);
        Actions.Margin = narrow ? new Thickness(0, 10, 0, 0) : default;
    }
}

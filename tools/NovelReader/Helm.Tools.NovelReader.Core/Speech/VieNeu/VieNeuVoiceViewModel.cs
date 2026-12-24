using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Helm.Sdk.Downloads;
using Helm.Tools.NovelReader.Host;

namespace Helm.Tools.NovelReader.Speech.VieNeu;

/// <summary>
/// The VieNeu voice in Novel Reader's settings, on the PC and the phone: whether it is on this device, the download
/// with its progress (it goes on from where it stopped), and removing it. Used on the UI thread; the installer's
/// events are posted through <see cref="IUiDispatcher"/>.
/// </summary>
public sealed partial class VieNeuVoiceViewModel : ObservableObject
{
    private readonly VieNeuInstaller _installer;
    private readonly IUiDispatcher _ui;
    private IDialogService _dialogs;

    [ObservableProperty] private bool _isInstalled;
    [ObservableProperty] private bool _isDownloading;
    [ObservableProperty] private double _progress;
    [ObservableProperty] private string _status = "";

    public VieNeuVoiceViewModel(VieNeuInstaller installer, IUiDispatcher ui, IDialogService dialogs)
    {
        _installer = installer;
        _ui = ui;
        _dialogs = dialogs;
        installer.Changed += (_, _) => _ui.Post(Update);
        installer.InstalledChanged += (_, _) => _ui.Post(() => InstalledChanged?.Invoke(this, EventArgs.Empty));
        Update();
    }

    /// <summary>The question before removing the voice, in the page's own dialogs.</summary>
    public void UseDialogs(IDialogService dialogs) => _dialogs = dialogs;

    /// <summary>The size to download, for the button ("Download (270 MB)").</summary>
    public string Size => Megabytes(_installer.Files.TotalSize);

    public bool CanDownload => !IsInstalled && !IsDownloading;

    /// <summary>The voice was downloaded or removed (on the UI thread): the voice list changes.</summary>
    public event EventHandler? InstalledChanged;

    [RelayCommand]
    private Task Download() => _installer.InstallAsync();

    [RelayCommand]
    private void Cancel() => _installer.Cancel();

    [RelayCommand]
    private async Task Remove()
    {
        if (!await _dialogs.ConfirmAsync("Gỡ giọng VieNeu?",
                $"Gỡ giọng ({Size}) khỏi máy này. Nghe đọc sẽ dùng giọng khác cho đến khi tải lại.", "Gỡ"))
            return;
        _installer.Remove();
    }

    private void Update()
    {
        IsInstalled = _installer.State == PinnedDownloadState.Installed;
        IsDownloading = _installer.State == PinnedDownloadState.Downloading;
        var total = _installer.Files.TotalSize;
        Progress = total == 0 ? 0 : (double)_installer.Downloaded / total;
        Status = _installer.State switch
        {
            PinnedDownloadState.Installed => $"Đã có trên máy ({Size}). Đọc không cần mạng, không gửi gì ra ngoài.",
            PinnedDownloadState.Downloading => $"Đang tải… {Progress:P0} ({Megabytes(_installer.Downloaded)} / {Size})",
            PinnedDownloadState.Failed => $"Tải bị dừng: {_installer.Error} Bấm Tải về để tải tiếp từ chỗ dừng.",
            _ when _installer.Downloaded > 0 => $"Mới tải một phần ({Megabytes(_installer.Downloaded)} / {Size}). Bấm Tải về để tiếp tục.",
            _ => $"Chưa có trên máy. Tải một lần ({Size}), sau đó đọc không cần mạng.",
        };
        OnPropertyChanged(nameof(CanDownload));
    }

    private static string Megabytes(long bytes) => $"{bytes / (1024.0 * 1024):0} MB";
}

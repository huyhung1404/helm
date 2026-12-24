using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Helm.Core.Ui;

namespace Helm.Tools.NovelReader.Ui;

/// <summary>Novel Reader's settings, shown as a sheet over the page (see <see cref="NovelReaderView"/>'s gear).</summary>
public partial class NovelSettingsView : UserControl
{
    private const string Sample = "Lâm Uyển ngẩng đầu nhìn trời, khẽ thở dài một hơi.";

    private readonly NovelReaderViewModel? _viewModel;
    private readonly INovelReaderPageHost? _host;
    private bool _sourcesOpen;

    /// <summary>For the XAML loader and the previewer only.</summary>
    public NovelSettingsView() => InitializeComponent();

    public NovelSettingsView(NovelReaderViewModel viewModel, INovelReaderPageHost host, Action close)
    {
        _viewModel = viewModel;
        _host = host;
        DataContext = viewModel;
        InitializeComponent();
        CloseButton.Click += (_, _) => close();
        DoneButton.Click += (_, _) => close();

        // What the platform has.
        OpenFolderButton.IsVisible = host.CanOpenFolders;
        PointerSettings.IsVisible = host.HasPointer;
        SystemVoiceButtons.IsVisible = host.CanAddSystemVoices;
        PhoneVoiceButtons.IsVisible = host.Phone is not null;
        BackgroundCard.IsVisible = host.Phone is not null;
        ScrapeSettings.IsVisible = host.Scraper is not null;
        NamesCard.IsVisible = host.CanUseTextFiles;
        NextChapterHint.Text = host.Phone is not null
            ? "Đọc hết chương này sang chương khác, cả khi tắt màn hình."
            : "Hết chương thì mở chương sau và đọc tiếp.";
        VoiceHint.Text = host.Phone is not null
            ? "Giọng VieNeu sau khi tải, và giọng tiếng Việt có sẵn của điện thoại. Âm thanh chỉ nằm trong bộ nhớ khi nghe, không lưu lại."
            : host.CanAddSystemVoices
                ? "Giọng VieNeu sau khi tải, và giọng của Windows. Tất cả đọc không cần mạng, không gửi gì ra ngoài."
                : "Giọng VieNeu sau khi tải, và giọng có sẵn của máy.";
        if (host.Phone is { } phone)
            BatteryNote.Text = phone.RunsFreelyInBackground
                ? "Đã tắt tối ưu pin cho Helm: Android cho phép đọc khi chạy nền."
                : "Nếu tắt màn hình một lúc thì ngừng đọc, hãy tắt tối ưu pin cho Helm (một số máy như Xiaomi, Oppo còn phải cho Helm chạy nền trong cài đặt riêng của hãng).";
        if (host.Lens is { } lens) LensArea.Content = new NovelLensCard(lens, viewModel);
    }

    private async void ImportDictionaries_Click(object? sender, RoutedEventArgs e)
    {
        if (_viewModel is null || _host is null) return;
        try
        {
            var paths = await _host.PickDictionariesAsync();
            if (paths.Count > 0) await _viewModel.ImportDictionariesAsync(paths);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            _viewModel.Message = "Không nhập được: " + ex.Message;
        }
    }

    private void Sources_Click(object? sender, RoutedEventArgs e)
    {
        _sourcesOpen = !_sourcesOpen;
        Motion.SetTurn(SourcesChevron, _sourcesOpen);
        SourcesPanel.IsVisible = _sourcesOpen;
    }

    private void Sources_LostFocus(object? sender, RoutedEventArgs e) => _viewModel?.ApplyDictionarySources(SourcesBox.Text ?? "");

    /// <summary>A sentence with the chosen voice: the phone's voices at once; VieNeu's need a novel open to read from.</summary>
    private void Listen_Click(object? sender, RoutedEventArgs e)
    {
        if (_host?.Phone is not { } phone || _viewModel is null) return;
        if (_viewModel.SelectedVoice is { IsOnPhone: true } voice)
        {
            ListenNote.IsVisible = false;
            phone.PreviewVoice(voice, Sample);
            return;
        }
        ListenNote.Text = "Mở một truyện rồi bấm nghe để nghe thử giọng này.";
        ListenNote.IsVisible = true;
    }

    private void InstallVoices_Click(object? sender, RoutedEventArgs e) => _host?.Phone?.InstallVoiceData();

    private void VoiceSettings_Click(object? sender, RoutedEventArgs e) => _host?.Phone?.OpenVoiceSettings();

    private void Battery_Click(object? sender, RoutedEventArgs e) => _host?.Phone?.OpenBatterySettings();

    private async void ExportNames_Click(object? sender, RoutedEventArgs e)
    {
        if (_viewModel is null || _host is null) return;
        if (await _host.PickSaveFileAsync("Xuất tên dùng chung cho mọi truyện", "Names.txt", ".txt") is { } path) _viewModel.ExportEntriesTo(null, EntryKind.Name, path);
    }

    private async void ImportNames_Click(object? sender, RoutedEventArgs e)
    {
        if (_viewModel is null || _host is null) return;
        if (await _host.PickTextFileAsync("Nhập tên dùng chung cho mọi truyện") is { } path) _viewModel.ImportEntries(null, EntryKind.Name, path);
    }
}

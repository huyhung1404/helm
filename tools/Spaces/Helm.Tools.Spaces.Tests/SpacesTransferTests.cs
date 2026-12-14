using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Helm.Sdk.Data;
using Helm.Sdk.Shell;
using Microsoft.Extensions.Logging.Abstractions;

namespace Helm.Tools.Spaces.Tests;

/// <summary>Export from one Helm's spaces (developer mode's test data) and import into another (the real data).</summary>
public sealed class SpacesTransferTests
{
    private sealed class MemoryBlobs : IToolBlobs
    {
        private readonly Dictionary<string, byte[]> _files = [];

        public async Task<ToolBlob> PutAsync(Stream source, IProgress<double>? progress = null, CancellationToken ct = default)
        {
            using var copy = new MemoryStream();
            await source.CopyToAsync(copy, ct);
            var id = Guid.NewGuid().ToString("N");
            _files[id] = copy.ToArray();
            return new ToolBlob(id, copy.Length, 1 << 16, 1, [1, 2, 3]);
        }

        public async Task ReadAsync(ToolBlob blob, Stream destination, IProgress<double>? progress = null, CancellationToken ct = default) =>
            await destination.WriteAsync(_files[blob.Id], ct);

        public bool IsCached(ToolBlob blob) => _files.ContainsKey(blob.Id);
    }

    private sealed class NowShell : IToolShell
    {
        public void Notify(string title, string message) { }
        public void Post(Action action) => action();
        public void OpenTool(string id) { }
    }

    private sealed class MemorySettings : IToolSettingsStore<SpacesSettings>
    {
        public SpacesSettings Current { get; } = new();
        public void Update(Action<SpacesSettings> change) => change(Current);
        public event EventHandler<SpacesSettings>? Changed { add { } remove { } }
    }

    private static (SpacesService Service, SpacesStore Store) Helm()
    {
        var store = new SpacesStore(new MemoryData());
        return (new SpacesService(store, new MemoryBlobs(), new NowShell(), new MemorySettings(), NullLogger.Instance), store);
    }

    private static byte[] Png()
    {
        using var square = new WriteableBitmap(new PixelSize(16, 16), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        return SpaceEditorView.SquarePng(square, 16);
    }

    [AvaloniaFact]
    public async Task Spaces_their_pictures_and_shared_apps_survive_the_trip()
    {
        var (dev, devStore) = Helm();
        var id = devStore.Create(new SpaceDraft("QDC Android", "#22D3EE", "Phone", 1));
        devStore.AddRule(id, new WindowRule("r1", AppKind.VsCode, "VS Code", "QDC_Android (Workspace)", null));
        await dev.SetAvatarAsync(id, Png());
        devStore.AddShared("Zalo.exe");

        using var file = new MemoryStream();
        Assert.Contains("1 space", await dev.ExportAsync(file));
        file.Position = 0;

        var (real, realStore) = Helm();
        Assert.Contains("Đã nhập 1 space", await real.ImportAsync(file));
        var space = Assert.Single(realStore.Spaces);
        Assert.Equal(("QDC Android", "Phone", 1), (space.Name, space.Icon, space.Hotkey));
        Assert.Equal("QDC_Android (Workspace)", Assert.Single(space.Windows).Match);
        Assert.NotNull(realStore.Record(space.Id)!.Avatar);
        Assert.NotNull(real.AvatarOf(space.Id));
        Assert.True(realStore.IsShared("zalo.exe"));
    }

    [AvaloniaFact]
    public async Task Importing_twice_keeps_one_of_each()
    {
        var (dev, devStore) = Helm();
        devStore.Create(new SpaceDraft("Helm", "#A78BFA", "Rocket", 2));
        using var file = new MemoryStream();
        await dev.ExportAsync(file);

        var (real, realStore) = Helm();
        file.Position = 0;
        await real.ImportAsync(file);
        file.Position = 0;
        Assert.Contains("trùng tên", await real.ImportAsync(file));
        Assert.Single(realStore.Spaces);
    }
}

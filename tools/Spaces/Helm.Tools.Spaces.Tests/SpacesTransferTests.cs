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

    [AvaloniaFact]
    public void A_stopped_service_raises_nothing_when_the_spaces_change()
    {
        var (service, store) = Helm();
        var raised = 0;
        service.Changed += () => raised++;
        store.Create(new SpaceDraft("A", "#22D3EE", "Phone", 1));
        Assert.True(raised > 0);

        service.Dispose(); // the tool stopped (reloaded, updated, turned off)
        raised = 0;
        store.Create(new SpaceDraft("B", "#A78BFA", "Rocket", 2));
        Assert.Equal(0, raised);
    }
}

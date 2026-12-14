using Avalonia.VisualTree;
using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Helm.Tools.Spaces.Tests;

/// <summary>The editor sheet over the in-memory backend, and the picture made square.</summary>
public sealed class SpaceEditorTests
{
    [AvaloniaFact]
    public void A_new_space_left_empty_is_not_kept()
    {
        var backend = new DemoSpacesBackend(SpacesDemoStage.Normal);
        var before = backend.Cards().Count;
        var editor = new SpaceEditorModel(backend, null);
        Assert.Equal(before + 1, backend.Cards().Count);
        editor.DoneCommand.Execute(null);
        Assert.Equal(before, backend.Cards().Count);
    }

    [AvaloniaFact]
    public void A_new_space_with_a_name_takes_a_free_hotkey_and_is_kept()
    {
        var backend = new DemoSpacesBackend(SpacesDemoStage.Normal);
        var editor = new SpaceEditorModel(backend, null);
        editor.Name = "Fairy box";
        editor.DoneCommand.Execute(null);
        var card = backend.Cards().Single(c => c.Name == "Fairy box");
        Assert.Equal(5, card.Space.Hotkey); // 1–4 are taken by the demo's spaces
    }

    [AvaloniaFact]
    public void Picking_an_icon_and_a_loose_window_changes_the_space()
    {
        var backend = new DemoSpacesBackend(SpacesDemoStage.Normal);
        var editor = new SpaceEditorModel(backend, backend.Cards()[1]);
        editor.PickIconCommand.Execute(editor.Icons.First(i => i.Name == "Star"));
        editor.Available[0].Add.Execute(null);
        var card = backend.Cards().Single(c => c.Id == editor.SpaceId);
        Assert.Equal("Star", card.Space.Icon);
        Assert.Contains(card.Windows, w => w.Title.Contains("YouTube"));
    }

    [AvaloniaFact]
    public void Delete_asks_once_then_deletes()
    {
        var backend = new DemoSpacesBackend(SpacesDemoStage.Normal);
        var editor = new SpaceEditorModel(backend, backend.Cards()[0]);
        editor.DeleteCommand.Execute(null);
        Assert.Contains(backend.Cards(), c => c.Id == editor.SpaceId);
        editor.DeleteCommand.Execute(null);
        Assert.DoesNotContain(backend.Cards(), c => c.Id == editor.SpaceId);
    }

    [AvaloniaFact]
    public void A_picture_is_cropped_square_and_made_small()
    {
        using var wide = new WriteableBitmap(new PixelSize(400, 200), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        var png = SpaceEditorView.SquarePng(wide, SpaceEditorView.AvatarSize);
        using var back = new Bitmap(new MemoryStream(png));
        Assert.Equal(new PixelSize(128, 128), back.PixelSize);
    }

    [AvaloniaFact]
    public async Task A_picture_shows_on_the_space()
    {
        var backend = new DemoSpacesBackend(SpacesDemoStage.Normal);
        using var square = new WriteableBitmap(new PixelSize(64, 64), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        var editor = new SpaceEditorModel(backend, backend.Cards()[0]);
        await editor.SetAvatarAsync(SpaceEditorView.SquarePng(square, 32));
        Assert.True(editor.HasAvatar);
        Assert.True(backend.Cards()[0].HasAvatar);
        editor.ClearAvatarCommand.Execute(null);
        Assert.False(backend.Cards()[0].HasAvatar);
    }

    [AvaloniaFact]
    public void An_open_app_picked_becomes_always_shown_and_leaves_the_list()
    {
        var page = SpacesDemo.Page(SpacesDemoStage.Normal);
        var notepad = page.SharedCandidates.Single(a => a.Exe == "notepad.exe");
        page.AddSharedCommand.Execute(notepad);
        Assert.Contains(page.Shared, a => a.Exe == "notepad.exe");
        Assert.DoesNotContain(page.SharedCandidates, a => a.Exe == "notepad.exe");
    }

    [AvaloniaFact]
    public void Always_shown_apps_can_be_set_before_any_space()
    {
        var page = SpacesDemo.Page(SpacesDemoStage.FirstRun);
        var view = new SpacesView(page);
        var window = new Avalonia.Controls.Window { Content = view, Width = 1000, Height = 900 };
        window.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var button = view.GetVisualDescendants().OfType<Avalonia.Controls.Button>().Single(b => b.Name == "AddSharedButton");
        Assert.True(button.IsEffectivelyVisible);
        window.Close();
    }
}
